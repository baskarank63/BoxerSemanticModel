## Requirements

### Requirement: Query endpoint accepts a semantic QueryRequest
The system SHALL expose `POST /api/v1/query` accepting a JSON body with `model`, `dimensions`, `measures`, `calculations`, `filters`, `order_by`, `limit`, `offset`, and `anchor_date` fields (`anchor_date` defaults to null, is supplied only via the payload, and is not used to build the SQL) (all snake_case, matching the wire contract exactly — including `order_by` and `anchor_date`, which do not bind under a bare camelCase policy), and SHALL validate the request before generating any database query.

#### Scenario: Valid request is accepted
- **WHEN** a client sends `POST /api/v1/query` with a valid `model`, `dimensions`, and `measures`
- **THEN** the system validates the request and proceeds to resolve the model and generate a query

#### Scenario: Missing model is rejected
- **WHEN** a client sends `POST /api/v1/query` without a `model` field
- **THEN** the system returns a 400/422 response and does not attempt query generation or execution

### Requirement: Measures are selected raw, never automatically aggregated
The system SHALL select each requested `measures` field as its raw column value — SHALL NOT wrap it in any aggregation function (`SUM`, `COUNT`, or otherwise). Aggregation is produced exclusively by requesting a named entry from `calculations` (see `GET /api/v1/models/{name}/schema`'s `calculations` catalog), whose own `formula` determines the aggregation function applied. A field may be requested as both a raw `measures` entry and, separately, as an aggregated `calculations` entry in the same query — they compile to distinct, independently-named result columns.

#### Scenario: A measure is selected without aggregation
- **WHEN** a query request includes `measures: ["sales.revenue"]` and no corresponding `calculations` entry
- **THEN** the generated query selects `sales.revenue` as its raw column value, with no `SUM`/`COUNT`/other aggregate function applied

#### Scenario: Dimensions with only measures do not trigger GROUP BY
- **WHEN** a query request includes `dimensions` and `measures` but no `calculations`
- **THEN** the generated query has no `GROUP BY` clause, since nothing in the SELECT list is an aggregate expression

#### Scenario: A measure and its calculation are requested together
- **WHEN** a query request includes `measures: ["sales.revenue"]` and `calculations: ["sales.revenue_sum"]`
- **THEN** the response includes both `sales.revenue` (the raw value) and `sales.revenue_sum` (`SUM(sales.revenue)`) as distinct columns

### Requirement: Query pipeline resolves model, provider, and schema before compiling
The system SHALL, for each request, resolve the named model, resolve its configured database provider, and resolve its schema before building the database query.

#### Scenario: Unknown model in query request
- **WHEN** a client sends `POST /api/v1/query` with a `model` that is not configured
- **THEN** the system returns a 404 response and does not generate or execute a query

### Requirement: Single-condition filters are supported
The system SHALL support a `filters` array entry expressed as a single `{ field, op, value }` condition.

#### Scenario: Single equality filter
- **WHEN** a query request includes `filters: [{ "field": "sales.region", "op": "=", "value": "South" }]`
- **THEN** the generated query includes a WHERE condition restricting `sales.region` to `South` using a bound parameter for the value

### Requirement: `in`/`not_in` filters accept an array value and render a parenthesized parameter list
The system SHALL accept an array as the `value` of an `in`/`not_in` condition, parse every element of that array (not the array's raw text), and render the condition as `field IN (...)`/`field NOT IN (...)` with one bound parameter per element.

#### Scenario: IN filter with multiple values
- **WHEN** a query request includes `filters: [{ "field": "sales.year", "op": "in", "value": [2025, 2026] }]`
- **THEN** the generated query's WHERE clause includes `sales.year IN (@p0, @p1)` with `@p0`/`@p1` bound to `2025`/`2026` as their own parameters — not a single parameter bound to the whole array, and not a bare `IN @p0` with no parentheses

#### Scenario: NOT IN filter with multiple values
- **WHEN** a query request includes `filters: [{ "field": "sales.region", "op": "not_in", "value": ["North", "East"] }]`
- **THEN** the generated query's WHERE clause includes `sales.region NOT IN (@p0, @p1)`

### Requirement: Nested AND/OR filter groups are supported
The system SHALL support filter entries expressed as `{ operator: "AND"|"OR", conditions: [...] }`, where each condition may itself be a leaf condition or another nested group, and SHALL preserve logical grouping with explicit parentheses in the generated query.

#### Scenario: AND group of two conditions
- **WHEN** a query request includes an AND group over `sales.region = 'South'` and `sales.year = 2026`
- **THEN** the generated query's WHERE clause combines both conditions with AND

#### Scenario: OR group of two conditions
- **WHEN** a query request includes an OR group over `sales.region = 'South'` and `sales.region = 'North'`
- **THEN** the generated query's WHERE clause combines both conditions with OR

#### Scenario: Nested AND containing an OR group preserves grouping
- **WHEN** a query request includes `AND(sales.region = 'South', OR(sales.year = 2025, sales.year = 2026))`
- **THEN** the generated query's WHERE clause is equivalent to `sales.region = 'South' AND (sales.year = 2025 OR sales.year = 2026)`, with parentheses preserving the OR group

### Requirement: Order by is supported with ascending and descending directions
The system SHALL support an `order_by` array of `{ field, desc }` entries, where `desc` is a boolean (`false` = ascending, `true` = descending, defaulting to `false` when omitted) generating ascending or descending order using the resolved provider's syntax.

#### Scenario: Ascending order
- **WHEN** a query request includes `order_by: [{ "field": "sales.revenue", "desc": false }]`
- **THEN** the generated query orders by `sales.revenue` ascending

#### Scenario: Descending order
- **WHEN** a query request includes `order_by: [{ "field": "sales.revenue", "desc": true }]`
- **THEN** the generated query orders by `sales.revenue` descending

#### Scenario: desc omitted defaults to ascending
- **WHEN** a query request includes `order_by: [{ "field": "sales.revenue" }]` with no `desc`
- **THEN** the generated query orders by `sales.revenue` ascending

### Requirement: Limit and offset are supported and validated
The system SHALL support `limit` and `offset` values, translate them into the resolved provider's pagination syntax, and SHALL reject invalid or unsafe pagination values. When `limit` is omitted, the system SHALL apply a default of 1000; a requested `limit` above 10000 SHALL be rejected.

#### Scenario: Valid limit and offset
- **WHEN** a query request includes `limit: 100` and `offset: 0`
- **THEN** the generated query returns at most 100 rows starting at offset 0, using the resolved provider's pagination syntax

#### Scenario: Invalid pagination value is rejected
- **WHEN** a query request includes a negative `limit` or `offset`
- **THEN** the system returns a 400/422 response and does not execute the query

#### Scenario: Omitted limit defaults to 1000
- **WHEN** a query request omits `limit`
- **THEN** the system applies an effective limit of 1000 rows, and the response's `meta.limit` reflects that value

#### Scenario: Limit above the maximum is rejected
- **WHEN** a query request includes `limit: 10001`
- **THEN** the system returns a 400/422 response and does not execute the query

### Requirement: Calculations can be requested alongside dimensions and measures
The system SHALL support a `calculations` array of calculation names (as advertised by `GET /api/v1/models/{name}/schema`'s `calculations` field), validate each against the resolved model's calculation catalog before compilation, and compile each into a SELECT expression using its catalog `formula`/`inputs`.

#### Scenario: Known calculation is compiled
- **WHEN** a query request includes `calculations: ["sales.revenue_sum"]`
- **THEN** the generated query's SELECT list includes `SUM(sales.revenue)` aliased to `sales.revenue_sum`, and the response's `columns` includes `sales.revenue_sum`

#### Scenario: Unknown calculation is rejected
- **WHEN** a query request includes a `calculations` entry not present in the resolved model's calculation catalog
- **THEN** the system returns a 400/422 response and does not compile or execute the query

#### Scenario: A calculation referencing a joined table extends the join plan
- **WHEN** a requested calculation's `inputs` reference a table not otherwise referenced by `dimensions`/`measures`/`filters`/`order_by`
- **THEN** the system includes that table in the join plan the same way an explicitly requested field would

#### Scenario: A calculation alone still groups by the requested dimensions
- **WHEN** a query request includes `dimensions` and `calculations` but no `measures`
- **THEN** the generated query still includes a `GROUP BY` over the requested dimensions, since the calculation compiles to an aggregate expression

### Requirement: Query response follows the defined QueryResponse contract
The system SHALL return a JSON response with top-level `model`, `columns`, `rows`, `row_count`, `timings`, and `sql`, plus a nested `meta` object containing `timestamp`, `model_was_cached`, `result_cache_hit`, `result_cache_key`, `active_refs`, `federated`, `federation_source_models`, `warnings`, `limit`, `offset`, and `has_more` — where every value reflects the actual query execution and is never hard-coded.

#### Scenario: Successful query returns real execution data
- **WHEN** a client sends a valid `POST /api/v1/query` request that executes successfully
- **THEN** the response's `model` matches the requested model, `columns` and `rows` match the executed query's result set, `row_count` equals the number of returned rows, `timings` reflects measured stage durations, `sql` contains the actual generated SQL, `meta.active_refs` lists the tables the query actually touched, and `meta.result_cache_hit`/`meta.model_was_cached` reflect the actual cache state for that request

#### Scenario: has_more reflects whether the page was full
- **WHEN** a query returns a number of rows equal to the effective `limit`
- **THEN** `meta.has_more` is `true`; when fewer rows are returned than the effective `limit`, `meta.has_more` is `false`

#### Scenario: No cross-model federation yet
- **WHEN** any query executes
- **THEN** `meta.federated` is `false` and `meta.federation_source_models` is `[]`, since a single query targets one resolved model/connection

### Requirement: Query execution captures stage timings
The system SHALL capture timing information for at least: `ref_inference_ms`, `cache_lookup_ms`, `model_resolve_ms`, `expression_build_ms`, `sql_compile_ms`, `db_execute_ms`, `serialize_ms`, `cache_store_ms`, and `total_ms`, without materially impacting query execution performance.

#### Scenario: Timings are populated for a successful query
- **WHEN** a client sends a valid `POST /api/v1/query` request
- **THEN** the response's `timings` object contains non-negative measured values for each defined timing field

### Requirement: Query results and metadata are cached according to configuration
The system SHALL use the configured cache provider to cache query results, and SHALL report `result_cache_hit` and `result_cache_key` reflecting whether the response was served from cache.

#### Scenario: Repeated identical query is served from cache
- **WHEN** a client sends the same `POST /api/v1/query` request twice in succession with caching enabled
- **THEN** the second response has `result_cache_hit: true` and a `result_cache_key` identical to the first response's key, without re-executing the underlying database query

#### Scenario: Cache isolates distinct queries and models
- **WHEN** two requests differ in `model`, `dimensions`, `measures`, `calculations`, `filters`, `order_by`, `limit`, `offset`, or `anchor_date`
- **THEN** the system computes distinct `result_cache_key` values for each and never returns one request's cached result for the other

### Requirement: Cache key is derived from connection identity and the full query payload
The system SHALL derive `result_cache_key` from, at minimum: the resolved connection's type (e.g., which database provider/engine the model is configured against), a non-reversible identity/fingerprint of the resolved connection (never the raw connection string or any credential it contains), and the full query request payload (model, dimensions, measures, calculations, filters, order_by, limit, offset, anchor_date). Two requests that differ in the resolved connection or in any part of the payload SHALL produce different cache keys; two requests identical in both SHALL produce the same key.

#### Scenario: Same payload against different connections produces different keys
- **WHEN** the same query payload is run against two models whose configured connections differ (different connection type or different underlying connection)
- **THEN** the resulting `result_cache_key` values differ, and neither request's cached result is returned for the other

#### Scenario: Cache key never contains the raw connection string
- **WHEN** `result_cache_key` is computed, logged, or returned in a response
- **THEN** it contains only a non-reversible identity/fingerprint of the connection, never the literal connection string or any embedded credential

### Requirement: Query request validation rejects invalid fields, operators, dimensions, measures, and calculations
The system SHALL validate `dimensions`, `measures`, `calculations`, filter `field` names, and filter `op` values against the resolved model's schema/calculation catalog and an allow-list of supported operators before compiling the query.

#### Scenario: Invalid filter operator
- **WHEN** a query request includes a filter with an unsupported `op` value
- **THEN** the system returns a 400/422 response and does not compile or execute the query

#### Scenario: Unknown dimension or measure
- **WHEN** a query request references a `dimensions` or `measures` field not present in the resolved model's schema
- **THEN** the system returns a 400/422 response and does not compile or execute the query

### Requirement: Query values are parameterized to prevent SQL injection
The system SHALL bind all user-supplied filter values as database parameters and SHALL NOT concatenate raw filter values into the generated SQL text.

#### Scenario: Filter value containing SQL metacharacters
- **WHEN** a query request includes a filter value containing characters such as `'` or `;`
- **THEN** the generated query passes the value as a bound parameter rather than embedding it directly in the SQL text, and the value is treated as literal data during execution

### Requirement: Filter values are coerced to the target column's data type before binding
The system SHALL coerce a filter value's runtime type to match the target column's actual data type (as resolved from the model's schema) before binding it as a query parameter, so that filtering a numeric/boolean column with a JSON string value does not fail due to a type mismatch the database refuses to resolve implicitly.

#### Scenario: A numeric string filters an integer column
- **WHEN** a query request includes `filters: [{ "field": "calendar.calendar_id", "op": "=", "value": "1" }]` and `calendar.calendar_id` is an integer column
- **THEN** the bound parameter is coerced to an integer value, and the query executes successfully rather than failing with a type-mismatch error from the database

#### Scenario: A non-numeric string filters a string column
- **WHEN** a query request includes a filter value that is already a string, filtering a string/text column
- **THEN** the value is bound unchanged — coercion only applies when the value's JSON type doesn't already match the target column's type

### Requirement: Query execution respects a configurable timeout
The system SHALL enforce a configurable execution timeout on the compiled query and SHALL return a controlled timeout error rather than letting the request hang indefinitely or surfacing a raw provider timeout/cancellation exception.

#### Scenario: Query exceeds the configured timeout
- **WHEN** a compiled query's execution exceeds the configured timeout
- **THEN** the system cancels execution and returns a controlled timeout error response instead of the raw database driver's timeout exception

### Requirement: Query execution failures return controlled errors
The system SHALL return a controlled error response when query execution fails, without exposing database credentials, connection strings, or unnecessary internal exception details.

#### Scenario: Underlying database rejects the compiled query
- **WHEN** the resolved database provider fails to execute the compiled query
- **THEN** the system returns an error response describing the failure category, and the response body does not contain the connection string, credentials, or raw provider exception internals
