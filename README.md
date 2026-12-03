# Boxer Semantic Model API

A database-agnostic REST API for querying semantic models — model discovery, schema/calculation
introspection, and ad-hoc aggregate queries — backed by PostgreSQL, MySQL, SQL Server, or StarRocks,
with pluggable Memory/Redis caching. All routes live under `/api/v1/*`.

## Contents

- [Running the API](#running-the-api)
- [Configuration](#configuration)
- [Authentication](#authentication)
- [Endpoints](#endpoints)
  - [GET /api/v1/health](#get-apiv1health)
  - [GET /api/v1/token](#get-apiv1token)
  - [GET /api/v1/models](#get-apiv1models)
  - [GET /api/v1/models/{name}/schema](#get-apiv1modelsnameschema)
  - [POST /api/v1/query](#post-apiv1query)
  - [POST /api/v1/cache/clear](#post-apiv1cacheclear)
- [Filters](#filters)
- [Calculations](#calculations)
- [Caching](#caching)
- [Error responses](#error-responses)
- [Logging](#logging)
- [Running tests](#running-tests)
- [Known limitations](#known-limitations)

## Running the API

```bash
cd src/BoxerSemanticModel
dotnet run
```

By default (`Properties/launchSettings.json`) the API listens on:

| Profile | URL |
|---|---|
| `http` | `http://localhost:5174` |
| `https` | `https://localhost:7165` (and `http://localhost:5174`) |

Running via an IDE ("Run"/"Debug") or `dotnet run` opens a browser straight to `GET /api/v1/health` by default
(`launchBrowser`/`launchUrl` in `launchSettings.json`).

**Swagger UI**: `http://localhost:5174/swagger/index.html`
**Raw OpenAPI document**: `http://localhost:5174/swagger/v1/swagger.json`

Swagger UI's "Authorize" button uses the `SelfIssuedBearer` HTTP bearer security scheme and expects a
token pasted from [`GET /api/v1/token`](#get-apiv1token) (paste the raw `access_token` value — no `Bearer `
prefix) — see [Authentication](#authentication). `QueryRequest`'s example payload in Swagger is
hand-authored (`Query/QueryRequestSchemaFilter.cs`) to show the real, working shape for every field —
including `order_by`'s `{"field", "desc"}` form — since Swashbuckle doesn't validate a custom example
against the actual JSON contract; a wrong example here would silently mislead every consumer who copies it.

## Configuration

All configuration lives in `src/BoxerSemanticModel/appsettings.json` (override per-environment with
`appsettings.<Environment>.json`, environment variables, or user-secrets — never commit real secrets).

```jsonc
{
  "Databases": {
    "Servers": [
      { "Provider": "PostgreSql", "ConnectionString": "Host=localhost;Port=5432;Username=postgres;Password=..." }
      // Add more entries to query multiple servers/providers at once — each contributes
      // its own set of discovered models (GET /api/v1/models is dynamic, not a static list).
    ]
  },
  "Cache": {
    "Enabled": true,
    "Backend": "Memory",        // "Memory" or "Redis"
    "ConnectionString": "",      // required if Backend is "Redis"
    "InstanceName": "BoxerSemanticApi:",
    "TimeToLiveSeconds": 300,
    "FailurePolicy": "FailOpen"  // "FailOpen" (serve live on cache failure) or "FailClosed" (503)
  },
  "Query": {
    "TimeoutSeconds": 30
  },
  "SelfIssuedToken": {
    "Issuer": "boxer-semantic-api",
    "Audience": "boxer-semantic-api",
    "SigningKey": "",            // required in non-Development environments; auto-generated in Development if left empty
    "TokenLifetimeSeconds": 3600,
    "Clients": []                 // { "ClientId": "...", "ClientSecretHash": "<SHA-256 hex of the secret>" }
  }
}
```

- `Databases:Servers[].Provider` must be one of `PostgreSql`, `MySql`, `StarRocks`, `SqlServer`. Each server's
  connection string format matches that provider's own driver (Npgsql / MySqlConnector / Microsoft.Data.SqlClient).
- `SelfIssuedToken:SigningKey` is a placeholder (`""`) in source control on purpose. In **Development**, an
  ephemeral random key is generated at startup if it's empty (logged at Warning — fine for local/demo use, but
  tokens stop validating across a restart). In any other environment, an empty key fails startup immediately
  with a clear error rather than a silent per-request 500.

## Authentication

Every endpoint requires a Bearer token **except** `GET /api/v1/health` and `GET /api/v1/token`, which are public.

```bash
curl http://localhost:5174/api/v1/token
# {"access_token":"eyJhbGciOi...","token_type":"Bearer","expires_in":3600}
```

Use the token on every other call:

```bash
curl http://localhost:5174/api/v1/models \
  -H "Authorization: Bearer eyJhbGciOi..."
```

Tokens are only honored via the `Authorization: Bearer <token>` header — a token passed as a query-string
parameter (`?access_token=...`) is treated as unauthenticated (401).

The token endpoint above is a mock/demo issuance path (no credentials required — "click and get a token" for
local testing, since no real identity provider is reachable in this environment). A real client-credentials
grant also exists (`POST` with client ID/secret configured under `SelfIssuedToken:Clients`), and a Keycloak-issued
OAuth2 Authorization Code Bearer token is honored too when that path is wired up in your environment.

## Endpoints

### `GET /api/v1/health`

Public. Never touches a model database. Probes the configured cache backend's live reachability.

```json
{ "status": "ok", "detail": "cache_memory=up" }
```

`detail` reports `cache_<backend>=up|down` — `cache_redis` or `cache_memory` depending on `Cache:Backend`,
genuinely probed on every call, never a hard-coded string.

### `GET /api/v1/token`

Public. See [Authentication](#authentication).

```json
{ "access_token": "eyJhbGciOi...", "token_type": "Bearer", "expires_in": 3600 }
```

### `GET /api/v1/models`

Lists semantic models discovered dynamically across every configured database server — not a static list.
A newly created database on an already-configured server appears here with no config change.

```json
{
  "models": [
    { "name": "boxersample", "description": "PostgreSql database 'boxersample'" },
    { "name": "bold_services", "description": "PostgreSql database 'bold_services'" }
  ]
}
```

### `GET /api/v1/models/{name}/schema`

Returns the dimension/measure/calculation catalog for one model. 404 if `{name}` isn't a discovered model.

```json
{
  "name": "boxersample",
  "dimensions": [
    { "name": "calendar.year_month", "type": "string", "nullable": false, "source_model": null }
  ],
  "measures": [
    { "name": "calendar.calendar_id", "type": "integer", "nullable": false, "source_model": null }
  ],
  "calculations": [
    {
      "name": "calendar.calendar_id_sum",
      "label": "Sum of calendar_id",
      "formula": "SUM(calendar.calendar_id)",
      "inputs": ["calendar.calendar_id"],
      "format": "number",
      "decimals": 0,
      "type": "integer",
      "source_model": null
    }
  ]
}
```

- A **string/date/boolean** column is classified as a `dimensions` entry; an **integer/decimal** column as a
  `measures` entry. Every field is named `table.column`.
- Decimal type strings render with a space after the comma: `decimal(38, 6)`.
- `calculations` is populated automatically — see [Calculations](#calculations).
- `source_model` is always `null` (no cross-model federation source exists yet — see [Known limitations](#known-limitations)).

### `POST /api/v1/query`

Executes a semantic query — resolves the model, validates the request against its schema, compiles
provider-specific parameterized SQL, executes it (or serves from cache), and returns the result.

**Request:**

```json
{
  "model": "boxersample",
  "dimensions": ["calendar.year_month"],
  "measures": ["calendar.calendar_id"],
  "calculations": ["calendar.calendar_id_count", "calendar.year_sum"],
  "filters": [
    { "field": "calendar.calendar_id", "op": "=", "value": "1" },
    { "field": "calendar.year", "op": ">=", "value": 2024 },
    {
      "operator": "OR",
      "conditions": [
        { "field": "calendar.quarter", "op": "=", "value": 1 },
        { "field": "calendar.quarter", "op": "=", "value": 2 }
      ]
    }
  ],
  "order_by": [{ "field": "calendar.year_month", "desc": false }],
  "limit": 100,
  "offset": 0,
  "anchor_date": null
}
```

| Field | Required | Notes |
|---|---|---|
| `model` | yes | Must be a model returned by `GET /api/v1/models`. |
| `dimensions` | no | Groupable fields (`table.column`), validated against the resolved schema. |
| `measures` | no | Selected **raw** — no aggregation function is applied. Want `SUM`/`COUNT`? Request the matching named entry from `calculations` instead (see below). Can be combined with `calculations` in the same request: whenever `calculations` is present, **every** raw column in the SELECT list — dimensions and measures alike — is included in `GROUP BY`, so the combination compiles to valid, executable SQL. |
| `calculations` | no | Named entries from the model's `calculations` catalog — see [Calculations](#calculations). The only source of aggregation. Unknown names return `422 unknown_calculation`. |
| `filters` | no | See [Filters](#filters). |
| `order_by` | no | `[{ "field": "...", "desc": false }]` — `desc` is a boolean: `false` = ascending, `true` = descending; omitted `desc` defaults to `false` (ascending). `field` must be a raw dimension/measure name — a calculation name here fails with `422 unknown_field` even though it's valid in `calculations`. |
| `limit` | no | Default **1000** when omitted; rejected above the max of **10000**. |
| `offset` | no | Default `0`. |
| `anchor_date` | no | Default `null`. A date (`"2026-10-09"` or ISO datetime) passed through the payload only — it is **not** used to build the SQL. It is part of the result-cache key, so requests differing only in `anchor_date` don't share a cache entry. An invalid date format returns `400`. |

Fields spanning more than one table are automatically joined via the schema's discovered foreign-key
relationships (bridging through an intermediate table when needed, even if no field from it is
requested); an unreachable combination returns `422 no_join_path`.

**Response:**

```json
{
  "model": "boxersample",
  "columns": ["calendar.year_month", "calendar.calendar_id", "calendar.calendar_id_count", "calendar.year_sum"],
  "rows": [
    { "calendar.year_month": "202401", "calendar.calendar_id": 1, "calendar.calendar_id_count": 1, "calendar.year_sum": 2024 }
  ],
  "row_count": 1,
  "timings": {
    "ref_inference_ms": 0, "cache_lookup_ms": 1.2, "model_resolve_ms": 3.4, "expression_build_ms": 0.5,
    "sql_compile_ms": 0.8, "db_execute_ms": 2.1, "serialize_ms": 0.1, "cache_store_ms": 0.9, "total_ms": 9.0
  },
  "sql": "SELECT \"calendar\".\"year_month\" AS \"calendar.year_month\", \"calendar\".\"calendar_id\" AS \"calendar.calendar_id\", COUNT(\"calendar\".\"calendar_id\") AS \"calendar.calendar_id_count\", SUM(\"calendar\".\"year\") AS \"calendar.year_sum\" FROM \"calendar\" WHERE \"calendar\".\"calendar_id\" = @p0 AND \"calendar\".\"year\" >= @p1 AND (\"calendar\".\"quarter\" = @p2 OR \"calendar\".\"quarter\" = @p3) GROUP BY \"calendar\".\"year_month\", \"calendar\".\"calendar_id\" ORDER BY \"calendar\".\"year_month\" ASC LIMIT 100 OFFSET 0",
  "meta": {
    "timestamp": "2026-09-11T10:53:19.6628059+00:00",
    "model_was_cached": false,
    "result_cache_hit": false,
    "result_cache_key": "657feccad2...",
    "active_refs": ["calendar"],
    "federated": false,
    "federation_source_models": [],
    "warnings": [],
    "limit": 100,
    "offset": 0,
    "has_more": false
  }
}
```
(verified live against `boxersample`)

- Every value is genuinely measured/computed — nothing in `timings`, `sql`, or `meta` is hard-coded.
- `has_more` is `true` when the returned row count reached the effective `limit` (more rows may exist).
- `result_cache_hit: true` on a repeat of an identical payload — see [Caching](#caching).
- `federated`/`federation_source_models` are always `false`/`[]` (no cross-model federation exists yet).

### `POST /api/v1/cache/clear`

Requires auth. Clears every cached entry (models, schemas, query results). Returns a generic, permissive
success shape (no fixed schema, same idea as the health response):

```json
{ "status": "ok", "cleared": true, "timestamp": "2026-09-11T10:53:19Z" }
```

## Filters

A `filters` array entry is either a **leaf condition** or a **group**:

```jsonc
// leaf
{ "field": "sales.region", "op": "=", "value": "South" }

// group — nests arbitrarily; a top-level array is implicitly AND-ed
{ "operator": "AND" | "OR", "conditions": [ /* leaves or nested groups */ ] }
```

Supported `op` values:

| `op` | SQL |
|---|---|
| `=` | `=` |
| `!=` | `<>` |
| `>` / `>=` / `<` / `<=` | same |
| `like` | `LIKE` |
| `in` | `IN (...)` — `value` is an array; expands to one bound parameter per element |
| `not_in` | `NOT IN (...)` — same |

All values are bound as parameters (never concatenated into SQL text) and **coerced to the target column's
actual type** before binding — e.g. `{"field": "calendar.calendar_id", "op": "=", "value": "1"}` against an
integer column binds as the integer `1`, not the string `"1"` (PostgreSQL rejects `integer = text` outright
without this).

## Calculations

`GET /api/v1/models/{name}/schema` auto-generates two kinds of calculation, both requestable by name in
`POST /api/v1/query`'s `calculations` array:

1. **Single-column suggested aggregation** — one per measure column, based on its data type: a string column
   suggests `COUNT`; an integer column suggests both `SUM` and `COUNT`; a decimal column suggests `SUM`.
   E.g. `sales.revenue` → `sales.revenue_sum` (`SUM(sales.revenue)`).
2. **Count ratio** — one per table with two or more measure columns, pairing the first two measures (in
   declared order): `{table}.{col1}_to_{col2}_count_ratio` → `COUNT(col1) / COUNT(col2)` (cast per-dialect so
   integer division doesn't truncate, `NULLIF`-guarded against divide-by-zero).

Requesting an unknown calculation name returns `422 unknown_calculation`. A calculation whose inputs span a
joined table is automatically included in the join plan.

## Caching

Model lists, per-model schemas, and query results are all cached via the backend configured under `Cache`
(`Memory` or `Redis`), with a uniform `TimeToLiveSeconds`. Query-result cache keys are a SHA-256 hash of the
resolved connection's type/identity plus the full canonicalized request payload (model, dimensions, measures,
calculations, filters, order_by, limit, offset) — two requests differing in any of those get
different keys; identical requests share a cache entry. The key is a non-reversible fingerprint: it never
contains a connection string or credential, even when logged.

On a cache-backend failure, `Cache:FailurePolicy` decides the behavior: `FailOpen` (default) falls back to
live execution; `FailClosed` returns `503 cache_unavailable` instead.

`POST /api/v1/cache/clear` clears everything.

## Error responses

Every error is a **flat** body — no `error` wrapper, no `details` array:

```json
{ "detail": "The requested dimension 'sales.regoin' does not exist in the model. Did you mean 'sales.region'?", "sql": null, "code": "unknown_dimension" }
```

- `detail` — human-readable, safe to show directly in dev tools. For an unknown dimension/measure/
  calculation/filter field, it includes a `Did you mean '<x>'?` suggestion when a sufficiently close
  real name exists on the model (computed by edit distance).
- `sql` — `null` for every error except one that occurred *after* the query compiled successfully
  (`query_execution_failed`, `db_timeout`), in which case it's the exact compiled SQL that was attempted.
- `code` — a stable, snake_case, machine-branchable identifier (see table below).

The request ID is **not** in this body — it's on the `X-Request-Id` response header, present on every
response (success or failure), for correlating a client-visible error with server-side logs. Error
responses never contain connection strings, credentials, access tokens, stack traces, or other internal
details.

| Status | Codes |
|---|---|
| 400 | `bad_request` (malformed JSON, or a field with the wrong JSON type, e.g. `"limit": "abc"`) |
| 422 | `unknown_dimension`, `unknown_measure`, `unknown_calculation`, `unknown_field` (an unknown filter/order-by field), `invalid_filter_operator`, `invalid_filter_group`, `no_join_path` |
| 401 | `authentication_required` (no token), `invalid_token` (present but malformed/expired) |
| 403 | `forbidden` — the handler exists, but no endpoint currently requires a specific role/scope, so in practice any valid token can call everything |
| 404 | `model_not_found` |
| 500 | `internal_server_error`, `query_execution_failed` |
| 503 | `database_unavailable`, `cache_unavailable` |
| 504 | `db_timeout` |

Full contract: `openspec/specs/api-error-handling/spec.md`.

## Logging

File-only — nothing is written to the console. Logs go under `<app directory>/logs` (`FileLogging:Directory`)
as two independently-rotating streams:

| File | Contents |
|---|---|
| `boxer-api-debug-*.log` | Everything below Error — request start/completion entries, cache hit/miss, etc. |
| `boxer-api-error-*.log` | Error and Fatal only — full exception type, message, and stack trace for every unhandled/infrastructure error. |

Each stream rolls to a new file at `FileLogging:MaxFileSizeMb` (10 MB by default) and keeps at most
`FileLogging:RetainedFileCount` files (3 by default) — the oldest file in that stream is deleted the moment a
new one would exceed the count. A separate background sweep (`FileLogging:CleanupIntervalHours`/`RetentionHours`,
default every 6h / 24h) additionally deletes any log file older than its retention window, independent of the
count-based rotation above.

Secrets (access tokens, passwords, connection strings) are never written to either stream.

## Running tests

```bash
dotnet test BoxerSemanticModel.slnx
```

## Known limitations

- **Providers**: PostgreSQL, MySQL, SQL Server, and StarRocks (via the MySQL-wire-protocol executor). No
  ClickHouse implementation.
- **No cross-model federation** — `source_model` is always `null`, `federated`/`federation_source_models`
  are always `false`/`[]`. A query targets exactly one resolved model/connection.
- **No write operations** — `POST /api/v1/query` is read-only.
- Full details and rationale for every design decision live in
  `openspec/changes/archive/2026-09-11-v2-semantic-api/design.md`; the current, authoritative
  requirements per capability live in `openspec/specs/*/spec.md` (e.g. `api-error-handling`,
  `semantic-query-api`).
