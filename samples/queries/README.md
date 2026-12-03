# Sample query payloads

Each file is a ready-to-use `POST /api/v1/query` body, built strictly from the fields in
[`schema-catalog.json`](schema-catalog.json) — the exact `GET /api/v1/models/boxersample/schema`
response this folder is validated against — and verified against the live local database
(Postgres, via `Databases:Servers[0]` in `appsettings.json`; `boxersample` is one of the
databases it discovers). Every file below returned `200 OK` with real rows when last checked
by running the app and firing each payload at it directly.

| File | Demonstrates |
|---|---|
| `01-measure-only.json` | A raw measure with no dimensions — every underlying row, capped at the default `limit` (1000); **not** aggregated (see "Measures vs. calculations" below). |
| `02-measure-and-dimension.json` | A dimension + a raw measure — still not grouped: the dimension value is just another raw column repeated on every row. |
| `03-measure-dimension-calculation.json` | A dimension + a `calculations` entry — the actual way to get one aggregated row per group. |
| `04-pagination-limit-offset.json` | `limit`/`offset` paging, with `order_by` for a stable page boundary. |
| `05-filter-single-condition.json` | A single leaf filter: `{field, op, value}`. |
| `06-filter-nested-and-or.json` | The top-level `filters` array (implicitly AND-ed) — two plain conditions plus a nested `{operator, conditions}` OR group — i.e. multiple AND conditions combined with an OR case in one query. |
| `07-multi-table-join.json` | `calendar` + `sales` in one query — auto-joined via the discovered FK (`sales.calendar_id -> calendar.calendar_id`). |
| `08-order-by.json` | Sorting a grouped result by a dimension, descending. |
| `09-multi-hop-join-calendar-branch-via-sales.json` | `calendar` + `branch` dimensions with **no `sales` field requested at all** — the join planner still bridges through `sales` (the only table with FKs to both) automatically. |
| `10-items-full-detail.json` | Multiple dimensions from a single table (`branch`), no join needed. |
| `11-calendar-fiscal-vs-gregorian.json` | `calendar.calendar_type_name` + `calendar.year_month` — this data has two calendar types, "Boxer Fiscal" and "Gregorian". |
| `12-dimensions-only-no-measures.json` | Dimensions with **no** measures/calculations at all — a plain (non-aggregated) listing; no `GROUP BY` is emitted since there's nothing to group for. |
| `13-filter-range-and-or.json` | A leaf `=` filter, a range filter (`>=`), and a nested OR group together on `calendar`, alongside two `calculations`. |
| `14-measure-calculation-dimension-complex.json` | A raw `measures` column combined with `calculations` **and** a dimension, plus a leaf filter, a range filter, and a nested OR group, `order_by`, and pagination — the full complex shape, now that `measures` + `calculations` compile correctly together (see below). |
| `15-measure-calculation-join-complex.json` | Same complex shape (`measures` + `calculations` + dimension + AND/OR filters + `order_by` + pagination) across a `branch` + `sales` join. |
| `16-measure-calculation-three-way-join-in-operator.json` | `measures` + `calculations` + two dimensions across a 3-table `calendar` + `branch` + `sales` join, using the `in` operator. |

## Measures vs. dimensions vs. calculations (verified against the running compiler)

This is the part most likely to surprise you coming from the old "measures auto-aggregate"
mental model — the current compiler (`SqlServerQueryPreparer`/`PostgreSqlQueryPreparer`/
`MySqlQueryPreparer`) does **not** work that way:

- **Dimensions** go in `dimensions` and are selected as raw columns. They only drive a
  `GROUP BY` when the request *also* has at least one `calculations` entry.
- **Measures** go in `measures` as the raw column name (e.g. `"sales.sell_excl_ty"`) and are
  selected **raw, with no aggregation function** — a measure with no dimensions returns one row
  per underlying database row (`01-measure-only.json`), not one aggregated total. Adding a
  dimension alongside a raw measure (`02-measure-and-dimension.json`) does not group anything
  either — every row still comes back, with the dimension value just tagging along.
- **Calculations** (from `GET /api/v1/models/{model}/schema`, e.g. `sales.sell_excl_ty_sum`,
  `sales.sales_id_count`) are the only thing that actually aggregates. Put the calculation's
  full name in the request's own `calculations` array (yes — unlike the old API, `calculations`
  *is* a real `QueryRequest` field, not just catalog metadata). Whenever `calculations` is
  present alongside any raw, non-aggregated column — `dimensions`, `measures`, or both — the
  compiler emits `GROUP BY` over **all** of them and wraps each calculation in its formula's
  aggregate function (`14`/`15`/`16` all exercise this: dimension + measure + calculations
  together, `GROUP BY` includes both the dimension and the measure). With no dimensions or
  measures at all, multiple `calculations` still work and collapse to a single aggregated row
  (e.g. `{"calculations": ["sales.sell_excl_ty_sum", "sales.sales_id_count"]}` → one row with
  both totals).

**Fixed (previously a known limitation):** requesting a raw `measures` column together with a
`calculations` entry used to fail at the database with Postgres error `42803` ("column must
appear in the GROUP BY clause or be used in an aggregate function"), because the compiler's
`GROUP BY` only ever listed `dimensions`, never `measures`. The fix — include `measures` in
`GROUP BY` too whenever `calculations` are present — is what makes `14`/`15`/`16` work; verified
live against `boxersample`, and unit-tested (`SqlCompilerTests.MeasureAndCalculation_...`,
`DimensionMeasureAndCalculation_...`).

## Filters

A filter node is either a leaf condition or a group:
```json
{ "field": "branch.is_active", "op": "=", "value": true }
{ "operator": "OR", "conditions": [ /* nested FilterNode[] */ ] }
```
The top-level `filters` array is implicitly AND-ed together, so mixing several plain conditions
with a group (as `06-filter-nested-and-or.json` and `13-filter-range-and-or.json` do) is the
normal way to express "condition AND condition AND (condition OR condition)". Groups nest
arbitrarily deep. Comparison operators aren't limited to `=` — `13-filter-range-and-or.json` uses
`>=` on `calendar.year` alongside the `=`/OR conditions. A scalar value is coerced to the target
column's real type before binding — a JSON string `"1"` filtering an integer column like
`calendar.calendar_id` is coerced to the integer `1`, verified live.

## Cross-table queries (joins)

Referencing fields from more than one table (dimensions, measures, calculations, filters, or
order-by) auto-joins via foreign keys discovered live from the database. In `boxersample`,
`sales` is the hub: it has FKs to both `calendar` (`sales.calendar_id`) and `branch`
(`sales.branch_id`), but `calendar` and `branch` have no FK to each other directly. Querying
`calendar` + `branch` dimensions together (`09-multi-hop-join-calendar-branch-via-sales.json`)
still works — the join planner silently routes through `sales` as the bridge table, even though
no `sales` field is requested anywhere in the payload; the compiled SQL shows both `INNER JOIN`s.
If two referenced tables truly have no join path, the request is rejected with
`422 NO_JOIN_PATH` naming the two tables, before it reaches the database.

## `order_by`: verified real contract

`order_by` (snake_case) takes a `{"field": "...", "desc": false|true}` shape: `desc: false`
(the default when omitted) sorts ascending, `desc: true` sorts descending. It binds and compiles
into a real `ORDER BY` clause — confirmed by inspecting the `sql` field the API echoes back in its
response. A camelCase `orderBy` payload is silently ignored: the request still returns `200 OK`,
but no `ORDER BY` is added. Use `order_by`/`desc`, not `orderBy`.

`order_by.field` is validated only against raw schema fields (`schema.HasField`), **not** against
calculation names — `{"field": "sales.sell_excl_ty_sum", "desc": true}` fails with
`422 INVALID_FILTER` ("does not exist in the model") even though that calculation is valid
everywhere else in the request. Sort by a raw dimension/measure column instead
(`08-order-by.json` does this).

## Auth

Every route except `GET /api/v1/token` requires a bearer token. Get one with:
```bash
curl -s http://localhost:5299/api/v1/token
```
It's a demo/no-credentials endpoint (`TokenController`) — no client id/secret needed locally.
Then send each sample as:
```bash
curl -s -X POST http://localhost:5299/api/v1/query \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d @01-measure-only.json
```

## Errors and status codes (verified live, current shape)

Every error response is a **flat** body — `{ "detail", "sql", "code" }` — no `error` wrapper, no
`details` array, no `request_id` in the body (the correlation ID is on the `X-Request-Id`
response header instead, on every response, error or not). `code` is always snake_case. `sql` is
`null` except when the query compiled successfully but failed during execution, in which case
it's the exact compiled SQL that was attempted. This replaced an earlier
`{"error":{"code","message","details","request_id"}}` shape with UPPER_SNAKE codes — see
`openspec/specs/api-error-handling/spec.md` for the authoritative, current contract.

| Case | Status | `code` | `sql` |
|---|---|---|---|
| Success | `200` | — | present (the compiled query that produced the rows) |
| Unknown dimension | `422` | `unknown_dimension` | `null` |
| Unknown measure | `422` | `unknown_measure` | `null` |
| Unknown calculation | `422` | `unknown_calculation` | `null` |
| Unknown filter/order-by field | `422` | `unknown_field` | `null` |
| Unsupported filter operator | `422` | `invalid_filter_operator` | `null` |
| Malformed filter group | `422` | `invalid_filter_group` | `null` |
| Two referenced tables have no join path | `422` | `no_join_path` | `null` |
| Unknown `model` | `404` | `model_not_found` | `null` |
| No bearer token | `401` | `authentication_required` | `null` |
| Malformed/expired bearer token | `401` | `invalid_token` | `null` |
| Valid token, insufficient permission | `403` | `forbidden` | `null` — the handler exists, but **no endpoint currently requires a role/scope**; `QueryController` is plain `[Authorize]`, so any valid token can call everything today |
| Configured database unreachable | `503` | `database_unavailable` | `null` |
| Configured cache unreachable (fail-closed policy) | `503` | `cache_unavailable` | `null` |
| Query exceeds the configured timeout | `504` | `db_timeout` | the compiled SQL that timed out |
| Query compiled but the database rejected it at execution | `500` | `query_execution_failed` | the compiled SQL that failed |
| Malformed JSON body, or a field with the wrong JSON type (e.g. `"limit": "abc"`) | `400` | `bad_request` | `null` — same flat shape as every other error; ASP.NET's default `ProblemDetails` no longer leaks through here |
| Unknown/extra top-level JSON key (e.g. `"not_a_real_field": true`) | `200` | — | Silently ignored — verified live, no error. `System.Text.Json` doesn't reject unmapped properties here. |
| Rate limiting | Not observed | — | No `429` seen under repeated/rapid requests during this testing |

**Did-you-mean suggestions:** an unknown dimension/measure/calculation/filter field gets a
suggestion appended to `detail` when a sufficiently close real name exists on the model, e.g.:
```json
{ "detail": "The requested measure 'sales.sell_excl_typo' does not exist in the model. Did you mean 'sales.sell_excl_ty'?", "sql": null, "code": "unknown_measure" }
```
verified live against `boxersample`. No suggestion is appended when nothing is close enough to be
useful — `detail` is just the base message in that case.

**`sql` on a real execution failure:** each dialect's query executor (`PostgreSqlQueryExecutor`,
`MySqlQueryExecutor`, `SqlServerQueryExecutor`) catches a provider exception raised *after* the
query already compiled and attaches the exact compiled SQL text to the `500 query_execution_failed`
/ `504 db_timeout` response — e.g.:
```json
{ "detail": "The query could not be executed.", "sql": "SELECT ... FROM \"sales\" ...", "code": "query_execution_failed" }
```
This is unit-tested directly (`ErrorMapperTests.QueryExecutionFailed_SurfacesTheCompiledSqlThatWasAttempted`)
rather than demonstrated against a specific live repro here, since the combination that used to
reliably trigger it (raw `measures` + `calculations`) is now a supported, working query — see above.

## Field coverage

Every field used above comes from `schema-catalog.json`. Fields *not* exercised in a sample are
mostly raw FK/id columns (`sales.branch_id`, `sales.calendar_id`, `branch.branch_id`,
`calendar.calendar_id`, etc.) that only ever appear as join keys, audit columns
(`*.created_by`/`updated_by`/`created_at`/`updated_at`), and a long tail of `sales`/`branch`
descriptive or numeric columns that follow the exact same patterns already shown (dimension in
`dimensions`, numeric column in `measures` or as a `_sum`/`_count` calculation) — listed here
rather than duplicated into more near-identical files.
