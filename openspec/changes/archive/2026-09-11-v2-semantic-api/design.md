## Context

This project exposes the `/api/v1/*` semantic REST API (`/api/v1/health`, `/api/v1/models`, `/api/v1/models/{name}/schema`, `/api/v1/query`, plus `/api/v1/token` and `/api/v1/cache/clear`) directly — see decision 24 below for why this is not an additive "V2" surface layered on an unmodified V1. It works against multiple database engines (PostgreSQL, MySQL, SQL Server, plus StarRocks) and multiple cache backends (in-memory, Redis, and a null backend for tests), selected through `appsettings.json`. The API layer does not hard-code assumptions about any one database's SQL dialect, metadata catalog, or pagination syntax. The provider abstraction, cache abstraction, controllers, services, and query-compilation layer are already implemented under `src/BoxerSemanticModel/`; this pass's own delta is decisions 24–28.

**Stack assumption — CORRECTED, no longer open.** A real OpenAPI document for this exact system (`bsl-open-api.json`, "BSL Semantic API v2") shows the *reference contract* is served by a **FastAPI (Python) service**, StarRocks-native (a single hand-rolled SQL compiler over one database engine, not a multi-provider abstraction), with YAML-driven model specs. It already implements a `v0`/`v1`/`v2` alias-routing pattern — `v2` and the deprecated `v0` are path-rewritten aliases of the canonical `v1` handlers — and already has working `/models`, `/models/{name}/schema`, `/query`, and `/cache/*` endpoints. OAuth2 access tokens are issued by a **Keycloak** realm ("Boxer SML"), with `authorizationUrl`/`tokenUrl`/`refreshUrl` all at `https://uat-bi-id.boxer.co.za/realms/Boxer%20SML/protocol/openid-connect/{auth,token}`. `OAuth2AuthorizationCodeBearer` is FastAPI's own security-scheme class name, not just OpenAPI vocabulary — confirming the earlier suspicion in this document.

### 23. Implementation language: C#/.NET, targeting the FastAPI reference contract
This repo (`Boxer`, with `Boxer.slnx`) is a **C#/.NET (ASP.NET Core) implementation** — not a rewrite of the reference FastAPI service. The two facts above are not in tension once separated: `bsl-open-api.json` is the *contract* this change targets (routes, request/response shapes, the OAuth2/Keycloak security scheme, field names like `active_refs`/`compiled_sql`/`result_cache_key`), and this document's earlier decisions (2–10, now removed; 11–22, still standing) describe how to realize that contract *in C#* — ASP.NET Core JWT Bearer authentication, an in-process SQL compiler targeting StarRocks, `IMemoryCache`/StackExchange.Redis for the cache backend, Swashbuckle/`Microsoft.AspNetCore.OpenApi` for the OpenAPI document. Every decision from here on that names a concrete library or idiom should be read as C#/.NET-specific unless stated otherwise.

**This invalidates decisions 2–10 below** (the `IDatabaseProvider` abstraction across PostgreSQL/MySQL/ClickHouse/SQL Server, the ASP.NET Core-flavored `ICacheProvider`/`IMemoryCache`/StackExchange.Redis design, and their `appsettings.json` configuration model) — the database and cache layers already exist in this system on a different, already-decided stack. Those decisions, and the `database-provider-abstraction`/`cache-provider-abstraction` specs and their tasks, have been removed from this change rather than rewritten in place; a full re-grounding of the remaining ASP.NET-flavored decisions (12–17: Swashbuckle, ASP.NET JWT Bearer, `ProblemDetails`-adjacent envelope, `Query:TimeoutSeconds` config) against FastAPI's actual idioms (its own `OAuth2AuthorizationCodeBearer` dependency, `HTTPValidationError`'s existing `{"detail": [{"loc","msg","type","input","ctx"}]}` shape for 422s, Starlette exception handlers) is still outstanding and has NOT been done as part of this pass — treat decisions 11–17 as provisional pending that pass, not as settled.

**Requirements below were finalized after task/spec authoring had already started** for this change, so they are folded into this same change rather than opened as a separate one.

### 24. Final direction: this is the V1 API, not an additive V2 surface — decisions 2–10 reinstated (scoped to 3 providers)
Supersedes decision 23's "targeting the FastAPI reference contract" framing above and the "invalidates decisions 2–10" claim in the Context section. By explicit product decision: this repo's `/api/v1/*` surface is its own contract — not a corrected description of the separate FastAPI/StarRocks/Keycloak reference service, and not a new `/api/v2/*` surface layered on an unmodified V1. The `IDatabaseProvider` abstraction that decisions 2–10 originally specified is genuine, in-scope work for this repo, and (as of this pass) is already implemented: `Data/PostgreSql`, `Data/MySql`, `Data/SqlServer`, resolved per configured server by `DatabaseProviderResolver`. Two adjustments from the original decisions 2–10 as drafted:
- **Scoped to 3 providers, not 4.** ClickHouse is dropped — no executor exists or is planned. StarRocks is supported as a bonus (it reuses the MySQL executor, being wire-protocol compatible) but is not the exclusive backend decision 23 assumed.
- **Discovery, not a static per-model registry.** Models are discovered dynamically per configured database *server* (Cube.js-style: each server contributes whatever databases it has), not read from a static `Databases[]` per-model config list as decisions 2–3 originally specified. See `DatabaseServerOptions`/`DatabaseOptions` in `Configuration/`.

The Keycloak OAuth2 Authorization Code Bearer authentication design (decisions 12, 22) and the Memory/Redis cache abstraction (decision 21) are unaffected by this correction — they were never part of decisions 2–10 and remain as designed.

### 25. QueryRequest JSON binding: explicit snake_case property names
`QueryRequest`'s properties (`Model`, `Dimensions`, `Measures`, `Filters`, `OrderBy`, `Limit`, `Offset`, `AnchorDate`) previously carried no `[JsonPropertyName]` attributes, unlike every response DTO. ASP.NET Core's default model-binding options (`JsonSerializerDefaults.Web`: camelCase policy, case-insensitive matching) bridge case but not underscores, so `order_by` and `anchor_date` silently failed to bind — those fields were always empty/null regardless of what a caller sent, with no error. Fixed by adding explicit `[JsonPropertyName("...")]` attributes to every `QueryRequest`/`OrderByClause` property, mirroring the response DTOs. A new `calculations` (`List<string>`) property was added the same way (decision 26).

### 26. `calculations` in QueryRequest: validated, joined, and compiled like measures
`POST /api/v1/query` accepts a `calculations` array of catalog calculation names (resolved the same way `GET /api/v1/models/{name}/schema` derives them — see decision 20 for single-column calculations and decision 27 for the new two-column kind). End-to-end wiring:
- **Validation**: `QueryValidator` resolves the schema's calculation catalog (`SchemaCatalogBuilder.Build(schema).Calculations`) and rejects an unrecognized name with `INVALID_CALCULATION`/422, before compilation — mirroring how dimensions/measures are already validated.
- **Join planning**: `JoinPlanResolver.CollectReferencedTables` resolves each requested calculation's `Inputs` (dotted `table.column` fields) and includes their tables, so a calculation spanning a joined table still produces a correct `INNER JOIN` rather than an unbound cross-table identifier.
- **Compilation**: each of the three preparers renders a calculation's known formula shapes — a single-input aggregation (reusing the aggregation function named in the catalog's `Formula`, e.g. `SUM(...)`) or the two-input count ratio (decision 27) — as a `SELECT` expression aliased to the calculation's own name, alongside dimension/measure columns.
- **GROUP BY**: a calculation alone (no measures requested) still triggers `GROUP BY` on the requested dimensions, since a calculation always compiles to an aggregate expression mixed with non-aggregated dimension columns — the previous `dimensions.Count > 0 && measures.Count > 0` condition would have produced invalid SQL for a dimensions+calculations-only request.
- **Cache key**: `calculations` (sorted) is included in `QueryCacheKeyBuilder`'s canonical payload, alongside dimensions/measures/filters/order_by/limit/offset/anchor_date — otherwise two requests differing only in requested calculations would collide.

### 27. Two-column count-ratio calculation: `COUNT(first measure) / COUNT(second measure)`
A literal implementation of an explicit product request ("first columns... COUNT(first)/COUNT(second)"), not a derived heuristic. For each table with 2 or more measure columns (numeric — string/date/boolean dimensions are never paired, preserving the existing "dimensions produce no calculations" invariant), `SchemaCatalogBuilder` generates exactly one additional calculation pairing that table's *first two measures in declared column order*: `{table}.{col1}_to_{col2}_count_ratio`, formula `COUNT(col1) / COUNT(col2)`. At query-compile time this becomes `CAST(COUNT(col1) AS <numeric type>) / NULLIF(COUNT(col2), 0)` in all three dialects — the explicit cast prevents PostgreSQL's/SQL Server's integer `/` from truncating (MySQL's `/` already promotes, but is cast too for cross-dialect consistency), and `NULLIF` avoids a divide-by-zero error when the second column is entirely null/empty in a group.

**Open question, flagged rather than guessed further**: the "first two measures in declared order" pairing is one reading of a genuinely ambiguous product note — it produces exactly one ratio calculation per table (not "for tables with only 2-3 columns", not "every pair of measures"), and pairs whichever two measures the schema introspection happens to declare first, which may not be the two columns actually intended. If this doesn't match the intended calculation, the fix is localized to `SchemaCatalogBuilder.BuildCountRatioCalculation` and its one call site.

### 28. QueryResponse reshaped to the nested `model`/`sql`/`meta` contract
The previous `QueryResponseDto` was flat (`columns`, `rows`, `row_count`, `timings`, `active_refs`, `model_was_cached`, `result_cache_hit`, `result_cache_key`, `timestamp`, `compiled_sql`, `warnings` all as siblings) and didn't match the documented `/api/v1/query` response shape. Reshaped to: top-level `model` (the resolved model name — previously absent from the response entirely), `columns`, `rows`, `row_count`, `timings`, `sql` (renamed from `compiled_sql`, kept top-level), and a new `meta` object nesting `timestamp`, `model_was_cached`, `result_cache_hit`, `result_cache_key`, `active_refs`, `warnings`, plus three fields that didn't exist before: `federated`/`federation_source_models` (always `false`/`[]` — no cross-model federation source exists yet) and `limit`/`offset`/`has_more` (echoing the effective pagination applied, with `has_more` true when the returned row count reached the effective limit). `active_refs` is now genuinely computed from `JoinPlanResolver.CollectReferencedTables` rather than hard-coded to `[]`, fixing a "Query Service builds `active_refs`... from actual execution state (no hard-coded values)" requirement violation that predates this pass.

Also enforces the documented `limit` semantics (`POST /api/v1/query`: "default 1000, max 10000") for the first time: `QueryService` normalizes a `null` limit to 1000 before validation/compilation/caching, and `QueryValidator` rejects `limit > 10000` the same way it already rejected negative values.

### 29. Health endpoint reports genuine cache-backend status in `detail` (supersedes decision 10)
A real example response — `{ "status": "ok", "detail": "cache_redis=up; metrics_redis=up" }` — confirmed `GET /api/v1/health` is not the dependency-free liveness check decision 10 assumed. `HealthController` now probes the configured `ICacheBackend` with a cheap `GetAsync` lookup and reports `cache_<backend>=up|down` in `detail`, where `<backend>` is `redis` or `memory` (or bare `cache` when caching is disabled) per the actually-configured `CacheOptions.Backend` — genuinely computed, not a hard-coded string, consistent with every other "no fabricated values" requirement in this API. `timestamp` is dropped from the response — the real contract's example doesn't carry one.

**`metrics_redis` is intentionally not reported.** This codebase has no separate metrics store/Redis instance — only the one `ICacheBackend` used for model-list/schema/query-result caching. Fabricating a second status entry for a subsystem that doesn't exist here would violate the same "no hard-coded/fabricated values" principle this decision otherwise upholds; the `detail` string reports only the dependency that's real. If a metrics subsystem is added later, its status joins the same semicolon-separated `detail` string.

**Alternative considered**: hard-code the literal example string (`"cache_redis=up; metrics_redis=up"`) to match the pasted contract byte-for-byte. Rejected — every other design decision in this document (timings, `active_refs`, `compiled_sql`/`sql`, cache-hit flags) explicitly rules out fabricated/hard-coded response values, and a health check that always claims "up" regardless of actual reachability is worse than a differently-shaped but honest one.

### 30. Calculation catalog entries gain `description`, `type`, `nullable`; decimal type strings gain a space
A real schema response example showed `CatalogCalculationDto` carrying three fields it didn't have: `description` (a one-line explanation, alongside the existing `label`), `type` (the calculation's own result type — `integer` for `COUNT`-based calculations since a count is never fractional, the source column's own type for `SUM`-based calculations, `decimal(38, 6)` for the count-ratio calculation from decision 27), and `nullable` (`false` for `COUNT` — a count is 0, never null; `true` for `SUM` and the count-ratio, both of which can produce SQL `NULL`: `SUM` over an empty/all-null group, the ratio via its `NULLIF` divide-by-zero guard). The same example also settled a formatting detail: decimal types render as `decimal(38, 6)` — a space after the comma — not `decimal(38,6)`; `ColumnInfo.CatalogTypeName` and the count-ratio calculation's hard-coded type string were both updated to match.

### 31. Empty `SelfIssuedToken:SigningKey` fails fast in non-Development, generates an ephemeral key in Development
`appsettings.json` ships `SelfIssuedToken:SigningKey` as `""` — a placeholder (decision 22/`SelfIssuedTokenOptions`: "must be provided via secret configuration, never hard-coded"), never meant to be a real key. Left empty, both token *issuance* (`SelfIssuedTokenService.IssueTokenFor`) and token *validation* (this scheme's `JwtBearerOptions.TokenValidationParameters`) threw `IDX10703` constructing a zero-length `SymmetricSecurityKey` — and because ASP.NET Core's authentication middleware evaluates the default scheme on every request regardless of `[AllowAnonymous]`, that took down every route, including `/api/v1/health` and `/api/v1/token`, not just protected ones — discovered live, not in the (signing-key-configured) integration test suite. Fixed via `AuthenticationSetup.ResolveSigningKey`, a `PostConfigure<SelfIssuedTokenOptions>` step: outside Development, an empty key now throws a clear startup `InvalidOperationException` naming the missing config key, instead of a per-request 500 with no diagnostic in the response body; in Development, a random ephemeral key is generated once (logged at Warning, gone on restart) so the mock "click and get a token" flow (`TokenController.IssueDemoToken`) works without manual secret setup. `Program.cs` forces this to run at startup (`app.Services.GetRequiredService<IOptions<SelfIssuedTokenOptions>>()`) rather than waiting for the first request — the fail-fast behavior tasks.md's 8.4 already (inaccurately) claimed was implemented.

### 33. `in`/`not_in` filter values: array parsing and parenthesized SQL rendering
Two compounding bugs, both found live testing a filter payload sent to `POST /api/v1/query`: `field IN [0,1]` reproducibly returned `QUERY_EXECUTION_FAILED` (Postgres: `syntax error at or near "$1"`).
1. **Rendering**: every operator, including `in`/`not_in`, rendered as `{field} {op} {single-parameter}` — a bare `field IN @p0` with the whole array bound to one ADO.NET parameter. `IN`/`NOT IN` require a parenthesized, comma-separated list; binding an entire array to one positional parameter isn't portable SQL for any of the three dialects. Fixed: each preparer's `RenderCondition` now special-cases `in`/`not_in` to expand the value into `({placeholder0}, {placeholder1}, ...)`, one bound parameter per element (a scalar value sent with `in`/`not_in` is wrapped as a single-element list so the parenthesized form is always emitted, even then).
2. **Parsing**: `FilterNode.ReadValue` had no `JsonValueKind.Array` case, so an array value fell through to the `GetRawText()` default and was bound as the *literal string* `"[0,1]"` — not a list at all. Fixed by adding an `Array` case that recursively reads each element into a `List<object?>`.

While fixing (2), a third, older bug surfaced: `JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.GetDouble()` — C#'s ternary type-unification rule picks `double` as the common type of `long`/`double` and silently widens *every* integer filter value to a double, even on the successful `TryGetInt64` branch, since there was no test asserting a parsed condition's value *type* (only its structural shape). Fixed by casting the `long` branch to `object` explicitly, which was the only change needed to preserve it as a boxed `long`.

### 32. `order_by.dir` is a string (`"asc"`/`"desc"`), not `order_by.desc` (a boolean)
Live testing against real query payloads surfaced a second wire-format mismatch, the same class of bug as decision 25: `OrderByClause` bound a `desc` boolean property, but the actual contract (confirmed by the pasted spec's own `{ "field": "calendar.year_month", "dir": "asc" }` example, and reproduced live: a request sending `"dir": "desc"` always sorted ascending) uses `dir: "asc"|"desc"`. Because `"dir"` didn't match any bound property, it was silently dropped rather than rejected — every `order_by` request silently sorted ascending regardless of what was asked for, with no error to signal the mismatch. Fixed by replacing `OrderByClause.Desc` (bool) with `OrderByClause.Dir` (string, `[JsonPropertyName("dir")]`, defaulting to `"asc"`) plus a computed `IsDescending` (case-insensitive `"desc"` comparison) that all three preparers now read instead of the old bare `Desc` flag.

### 34. Filter values are coerced to the target column's actual data type before binding
Live testing with a real query (`filters: [{ "field": "calendar.calendar_id", "op": "=", "value": "1" }]` against an integer column) reproducibly 500'd: `QUERY_EXECUTION_FAILED`, PostgreSQL `42883: operator does not exist: integer = text`. The JSON value `"1"` is a string; bound as-is, Npgsql sends it as a `text`/`varchar` parameter, and PostgreSQL — unlike MySQL/SQL Server, which coerce more leniently — refuses to compare it against an `integer` column without an explicit cast. Fixed with a new dialect-agnostic `FilterValueCoercion.Coerce(value, field, schema)` (mirrors `FilterOperators`: shared logic, per-dialect quoting stays in each preparer), called from every `RenderCondition` (including each element of an `in`/`not_in` array) before the value reaches `nextParam`. Coercion rules: a numeric-looking string filtering an `Integer` column becomes a `long`; filtering a `Decimal` column becomes a `decimal`; `"1"`/`"0"`/`"true"`/`"false"` filtering a `Boolean` column becomes a `bool`; anything that doesn't match a known coercion (including all `String`/`Date`/`Other` columns) passes through unchanged. Column type is resolved from the already-available `ModelSchema`, so no new schema lookups are introduced.

### 36. File-only logging, split into debugging and error streams, 3 retained files each
By explicit product decision: no console sink (file only), and two independently-rotating file streams instead of one interleaved stream — `boxer-api-debug-*.log` (everything below Error) and `boxer-api-error-*.log` (Error and Fatal only), so an operator can tail just the error stream without wading through routine request-start/completion Information entries. Implemented as two Serilog sub-loggers (`WriteTo.Logger(... .Filter.By[Including|Excluding]Only(evt.Level >= Error) ...)`) under one `LoggerConfiguration`, each with its own `File` sink. `FileLoggingOptions.RetainedFileCount` default changed from 10 to 3 — Serilog's `retainedFileCountLimit` already deletes the oldest file in a stream the moment a new one would exceed that count, so no new deletion logic was needed, only the config default (and the matching explicit value in `appsettings.json`, which previously pinned 10). `MaxFileSizeMb` (10 MB) is unchanged. The existing age-based `LogRetentionCleanupService` (deletes files older than `RetentionHours`, default 24h) is unaffected and continues to run alongside this — it's an independent, time-based safety net, not the mechanism this decision's count-based "3 files, delete oldest" requirement relies on.

Separately (dev-run convenience, not part of the API contract): `Properties/launchSettings.json`'s `http`/`https` profiles now set `launchBrowser: true` and `launchUrl: "api/v1/health"`, so running the project (IDE "Run"/`dotnet run`) opens a browser straight to the health check instead of nothing or Swagger.

### 35. `required_filters` dropped from the schema response
`SchemaResponseDto` carried a `required_filters: []` field with no configuration source ever populating it (see decision 20's context and `SchemaService`'s "left null/empty rather than guessed" notes). Confirmed via direct product feedback against the live `/api/v1/models/{name}/schema` response that this field is not part of the expected contract at all — not merely an always-empty one. Removed the field entirely from `SchemaResponseDto`, `SchemaCatalogBuilder`, and this change's specs, rather than continuing to emit a placeholder no client should read.

## Goals / Non-Goals

**Goals:**
- Provide a database-provider-independent API/service layer; all provider-specific behavior lives behind `IDatabaseProvider`.
- Support configuration-driven selection of database provider (per model) and cache provider (global).
- Translate a semantic `QueryRequest` (dimensions, measures, nested AND/OR filters, order_by, limit/offset, anchor_date) into safe, parameterized, provider-specific SQL.
- Report genuine execution telemetry (timings, cache hit/miss, compiled SQL) in every query response — no hard-coded/fabricated values.
- Cache model lists, schemas, and query results with keys that fully isolate one model/query from another.
- Prevent SQL injection: all values parameterized; all field/table/column/operator names validated against the resolved model's schema before use in generated SQL.

**Non-Goals:**
- No support for write operations (INSERT/UPDATE/DELETE) through `/api/v1/query` — read-only semantic queries only.
- No UI/client changes.
- No ClickHouse implementation (see decision 24) — scoped to PostgreSQL, MySQL, and SQL Server (StarRocks supported as a bonus via the MySQL executor).
- No distributed query planning/joins across multiple configured databases in a single request.
- No cross-model federation (`federation_source_models` is always `[]` — see decision 28) — a single query targets one resolved model/connection.

## Decisions

### 1. Layered architecture
Controllers → Application Services (Model / Schema / Query) → Query/Semantic Layer (validation + SQL compilation) → `IDatabaseProvider` → Database. `ICacheProvider` is injected directly into the application services, not into the provider layer, so caching policy stays independent of the database engine.

**Alternative considered**: Push caching into each `IDatabaseProvider` implementation. Rejected — would duplicate cache-key logic per provider and couple cache policy to database specifics.

### 2. `IDatabaseProvider` abstraction
```
IDatabaseProvider
  Task Connect(...)
  Task<IReadOnlyList<TableInfo>> GetTables()
  Task<IReadOnlyList<ColumnInfo>> GetColumns(string table)
  Task<QueryResult> ExecuteQuery(CompiledQuery query)
  void Dispose()
```
Each provider implementation (PostgreSql, MySql, ClickHouse, SqlServer) owns: connection creation, information-schema/catalog queries for tables/columns, identifier quoting, parameter binding syntax, pagination syntax (`LIMIT/OFFSET` vs `OFFSET/FETCH`), and type mapping to a common `ColumnInfo.DataType`.

**Alternative considered**: A single provider using an ORM (e.g., Dapper/EF Core) with provider-agnostic LINQ. Rejected for this change — the nested AND/OR filter tree and per-provider pagination/identifier-quoting differences are easier to control precisely with a dedicated SQL-compilation layer than to express reliably through a general-purpose ORM abstraction across four dialects, especially for ClickHouse which EF Core does not support natively.

### 3. Provider resolution is per-model, not global
Configuration is a `Databases[]` array (name, description, provider, connection string), not a single global `Database` setting. The Model Service resolves the provider instance by model name on each request (or via a small provider-instance cache), enabling multiple models on different engines simultaneously (as shown in the requirement's `sales` (PostgreSQL) / `analytics` (ClickHouse) example).

### 4. Query compilation as a distinct stage
`QueryRequest` → validate (model exists; dimensions/measures/filter fields exist in schema; operators are in an allow-list) → build an internal filter-expression tree → compile to `CompiledQuery { Sql, Parameters }` via a provider-specific `ISqlCompiler`. Compilation and execution are separate steps so `compiled_sql` can be captured for the response even when execution fails validation-adjacent checks, and so unit tests can assert on generated SQL without a live database.

**Alternative considered**: Have each `IDatabaseProvider` compile its own SQL end-to-end from the raw `QueryRequest`. Rejected — would duplicate filter-tree-to-WHERE-clause logic (including AND/OR parenthesization) in four places instead of one shared compiler with four dialect-specific renderers for SELECT/JOIN/LIMIT/quoting.

### 5. Filter tree representation
Filters parse into a recursive structure: a leaf `{ field, op, value }` or a group `{ operator: AND|OR, conditions: [...] }` where conditions may themselves be leaves or nested groups. The compiler renders groups with explicit parentheses to preserve logical grouping exactly as specified in the requirement's AND+OR example.

### 6. Parameterization and validation (SQL injection prevention)
- All filter **values** become provider-specific bound parameters (e.g., `@p0`, `$1`) — never string-concatenated.
- All filter **fields**, `dimensions`, `measures`, and `order_by.field` are validated against the resolved model's schema (existing table/column) before being interpolated as identifiers, and are then rendered through the provider's identifier-quoting rule.
- `op` values are validated against a fixed allow-list (`=, !=, >, >=, <, <=, IN, LIKE`, etc.) before compilation; unknown operators are rejected with 400.

### 7. Cache key strategy
`ICacheProvider.Get/Set(string key, ...)` with keys built as a stable hash (e.g., SHA-256) of a canonical JSON serialization of: model name, sorted dimensions, sorted measures, canonicalized filter tree, order_by, limit, offset, anchor_date, and a version/fingerprint of the model's resolved configuration (provider + connection identity, not the raw connection string). Canonicalization (stable key ordering, no whitespace) guarantees two logically-identical requests hit the same cache entry and no two distinct requests collide.

Model-list and per-model-schema caches use simpler fixed keys (`models:list`, `schema:{modelName}`) scoped by model name, invalidated by TTL (not by write operations, since this API is read-only).

### 8. Cache provider abstraction
```
ICacheProvider
  Task<T?> Get<T>(string key)
  Task Set<T>(string key, T value, TimeSpan ttl)
  Task Remove(string key)
```
`MemoryCacheProvider` wraps `IMemoryCache`; `RedisCacheProvider` wraps `IConnectionMultiplexer` (StackExchange.Redis) with the configured `InstanceName` as a key prefix. Selection is a single `Cache:Provider` config switch resolved once at startup via DI.

### 9. Timing capture
A lightweight `Stopwatch`-based `QueryTimings` accumulator is threaded through the query pipeline (ref inference → cache lookup → model resolve → expression build → SQL compile → DB execute → serialize → cache store), with each stage recording its own elapsed milliseconds. This adds negligible overhead (a handful of `Stopwatch` calls) and avoids cross-cutting instrumentation frameworks for this change.

### 10. Health endpoint independence
Superseded by decision 29 below — kept here only as a record that the original draft assumed no dependency checks at all before a live cache-status `detail` field was confirmed against the real contract.

### 11. Error handling shape
Superseded by decision 13 below — kept here only as a record that the original draft assumed a bare `ProblemDetails` body before the standardized `{ error: {...} }` envelope was finalized.

### 12. Centralized OAuth 2.0 Authorization Code Bearer authentication
A single ASP.NET Core authentication handler (JWT Bearer scheme) validates the `Authorization: Bearer <token>` header and is applied via `[Authorize]` (or an equivalent endpoint-level policy) to `/api/v1/models`, `/api/v1/models/{name}/schema`, and `/api/v1/query`. `/api/v1/health` is registered with `[AllowAnonymous]` and never evaluates the token. Token acceptance is header-only — no query-string fallback is registered on the JWT Bearer options, so a token passed as `?access_token=...` is treated as unauthenticated, not as an alternate credential. Issuer/audience/signing-key trust configuration (authority URL, audience, valid issuers) lives in a new `Auth` configuration section, resolved once at startup.

**Alternative considered**: Per-endpoint manual token parsing/validation in each controller. Rejected — the requirement explicitly calls for a centralized mechanism reused across all protected endpoints; a single middleware/handler avoids duplicating signature/expiry validation logic three times and keeps `401` vs `403` semantics consistent.

### 13. OpenAPI/Swagger declares and exercises the OAuth2 Authorization Code scheme
Swashbuckle's `AddSecurityDefinition` registers an `oauth2` scheme with an `AuthorizationCode` flow (`authorizationUrl`, `tokenUrl`, `scopes` sourced from the `Auth` configuration section), and `AddSecurityRequirement` applies it to every operation except `/api/v1/health`. `SwaggerUIOptions` is configured with `OAuthClientId` (and PKCE where supported) so the Swagger UI "Authorize" button can drive a real Authorization Code exchange against the configured identity provider, rather than requiring testers to paste a token manually. This keeps the OpenAPI document and the actual runtime authentication behavior in sync — the same `Auth` configuration values feed both.

**Alternative considered**: Document the scheme in OpenAPI but leave Swagger UI's OAuth2 config unset, requiring manual `Authorization` header entry per request in "Try it out." Rejected — the requirement to "handle Swagger" implies testers should be able to authenticate through the UI, not work around it.

### 14. Standard V2 error envelope and status-code mapping
Every V2 endpoint returns errors as `{ "error": { "code": "<UPPER_SNAKE>", "message": "<human readable>", "details": [...], "request_id": "<id>" } }`, built by a single exception-handling middleware/filter shared across all V2 controllers (this is what decision 11 originally gestured at with `ProblemDetails`; this envelope replaces that choice outright). Status codes are selected by failure category, not defaulted to 500:

| Status | Category | Example `code` |
|---|---|---|
| 400 | Malformed request (bad JSON, invalid `limit`/`offset`/`anchor_date` format) | `BAD_REQUEST` |
| 401 | Missing/invalid/expired bearer token | `AUTHENTICATION_REQUIRED`, `INVALID_TOKEN` |
| 403 | Authenticated but not permitted | `FORBIDDEN` |
| 404 | Unknown model | `MODEL_NOT_FOUND` |
| 422 | Structurally valid but semantically invalid (unknown dimension/measure/filter field/operator, malformed filter group) | `VALIDATION_ERROR`, `INVALID_DIMENSION`, `INVALID_MEASURE`, `INVALID_FILTER`, `INVALID_FILTER_OPERATOR`, `INVALID_FILTER_GROUP` |
| 429 | Rate limit exceeded (only if/when rate limiting is enabled — not implemented by this change) | `RATE_LIMIT_EXCEEDED` |
| 500 | Unexpected application error, or query execution rejected by the database after successful compilation | `INTERNAL_SERVER_ERROR`, `QUERY_EXECUTION_FAILED` |
| 503 | Configured database or cache dependency unreachable | `DATABASE_UNAVAILABLE`, `CACHE_UNAVAILABLE` |
| 504 | Query exceeded the configured execution timeout | `QUERY_TIMEOUT` |

409 is defined in the shared catalog for completeness but is not used by any V2 operation in this change (no model-registration/write endpoints exist that could conflict).

**Alternative considered**: Keep `ProblemDetails` and add custom extension members (`code`, `details`) to it. Rejected — the required shape (`error.code`/`error.message`/`error.details`) does not nest under `ProblemDetails`' `type/title/status/detail/instance` fields without an awkward mismatch; a small dedicated envelope type is simpler to keep consistent across handlers.

### 15. Correlation / request ID
An early-pipeline middleware assigns (or reads an inbound `X-Request-Id`) a request ID, sets it as the response header `X-Request-Id`, and makes it available to the error-envelope builder (as `error.request_id`) and to the structured logger (as a log-scope property) for every request — success or failure.

### 16. Configurable query execution timeout
`IDatabaseProvider.ExecuteQuery` accepts a timeout (sourced from a `Query:TimeoutSeconds`-style configuration value, per-model overridable). A provider-level timeout (e.g., `CommandTimeout` for ADO.NET-based providers) triggers a `QUERY_TIMEOUT`/504 response rather than surfacing the raw provider cancellation/timeout exception.

### 17. Cache failure policy is configurable, not hard-coded fail-open
The cache-failure behavior is a configuration value (`FailOpen | FailClosed`, default `FailOpen`). On a cache-backend exception, callers check the configured policy: `FailOpen` logs and proceeds to direct database execution; `FailClosed` returns a `CACHE_UNAVAILABLE`/503 error without attempting the database call. No longer provisional — decision 21 below reinstates a concrete Memory/Redis backend abstraction this policy attaches to.

### 21. Memory and Redis cache backends, configuration-driven, with configurable TTL
Reinstates a cache-backend abstraction (removed earlier in this design when decisions 2–10 were struck for being built on a wrong .NET/multi-database assumption) — this piece is genuine new work regardless of stack, since the real system's `/cache/stats` endpoint currently only advertises a Memory backend. A single cache-backend interface is implemented twice: an in-memory backend and a Redis-backed one. The active backend, Redis connection details, and the cache TTL are all read from application configuration (config keys are an implementation detail for whichever config system the real FastAPI service already uses — `pydantic-settings`, `.env`, or similar — not literally `appsettings.json`; the earlier assumption that this project was ASP.NET Core has already been corrected in the Context section above). TTL is configurable independently of backend choice and applies uniformly to model-list, schema, and query-result cache entries.

Cache-key scoping is split across two places rather than one, deliberately: `semantic-query-api`'s "Cache key is derived from connection identity and the full query payload" requirement owns the query-result key formula (type + connection identity + payload, decision 19); this decision's own spec (`cache-provider-abstraction`) owns the simpler model-list (fixed key) and per-model schema (keyed by model name) cases. Restating the query-result formula here too would create two sources of truth for the same key.

**Alternative considered**: Define one cache-key formula for all three cache kinds (models, schema, query results) in a single place. Rejected — model-list and schema keys don't need a query payload or connection fingerprint (there's no payload to hash for a model-list request), so forcing them through the same formula as query-result keys would be needless generality.

### 19. Cache key formula and request lifecycle logging
`result_cache_key = hash(connection_type, connection_identity, canonical_json(query_payload))`, where `connection_identity` is a non-reversible fingerprint of the resolved connection (e.g., a hash of provider name + host/database name, or a stable config-entry ID) — **not** the raw connection string, since that carries credentials and would otherwise violate decision 14's "never expose connection strings" rule the moment a cache key was logged or echoed back. `query_payload` is the full `QueryRequest` body canonicalized (stable key order, no incidental whitespace differences) so that requests identical in substance always hash identically. This single hash-of-payload approach replaces the earlier, more granular "hash each field separately" framing from the original (now-removed) cache-provider-abstraction spec — the two are equivalent in effect (any differing field changes the hash) but simpler to implement and reason about.

Every V2 request additionally logs two structured entries: a **start** entry (request ID, endpoint, method, timestamp, model where applicable) written before business logic runs, and a **completion** entry (request ID, endpoint, status code, duration) written after the response is built. For the three data-bearing endpoints (`models`, `schema`, `query`), the completion entry also records `data_source: cache | database` and, when a cache lookup happened, the cache key used — logged as the same non-reversible `connection_identity`-based fingerprint, never the raw connection string.

**Alternative considered**: Log the raw connection string alongside the cache key for easier debugging. Rejected outright — this directly contradicts an already-established requirement (decision 14 / the "Error responses never expose sensitive or internal details" and "Secrets are excluded from logs" requirements) that connection strings and credentials never appear in logs. A debugging need for connection identity is served by the non-reversible fingerprint (which is still enough to tell two different connections apart) without the security regression.

### 20. Column-level default aggregation suggestion
Each column returned by `GET /api/v1/models/{name}/schema` gets a `suggested_aggregations: string[]` field, mapped purely from the column's data type: `string`/text → `["COUNT"]`, `integer` → `["SUM", "COUNT"]`, `decimal`/floating-point → `["SUM"]`. This is a static type→aggregation lookup table, not a heuristic over column names or content — it mirrors the same kind of default the real system's existing `/builder/fact/{table}` introspection endpoint already does when suggesting measures from raw columns, but surfaced here as read-only metadata on the schema response rather than as part of the model-building workflow. It is advisory only: the query endpoint still accepts any valid aggregation a caller requests for a given field, regardless of what's suggested.

**Alternative considered**: Infer aggregation suggestions from column semantics (e.g., a column named `*_id` suggests COUNT even if numeric). Rejected for this pass — the requirement as given is a plain type-based rule; name-based heuristics are a separate, fuzzier feature that would need its own scoping.

### 22. Client-credentials token issuance, dual-issuer bearer validation
A new endpoint accepts a client ID + client secret and issues a self-signed bearer token, for machine-to-machine callers that can't complete an interactive Authorization Code flow against Keycloak. The token's expiry defaults to 1 hour and is read from application configuration (overridable without a code change). Response shape follows the standard OAuth2 client-credentials token response (`access_token`, `token_type`, `expires_in`).

This means the bearer-validation mechanism from decision 12 now has **two issuers to trust**, not one: a Keycloak-issued token (validated against Keycloak's realm/issuer/JWKS, as originally designed) and a self-issued token (validated against this service's own signing key). The validator must distinguish which issuer signed a given token (e.g., by `iss` claim) and apply the matching verification path — decision 12 as originally written assumed a single trusted issuer and needs this amendment before implementation.

**C# implementation approach** (per decision 23: this repo is C#/.NET): register two named JWT Bearer authentication schemes in ASP.NET Core — one configured with Keycloak's authority/JWKS endpoint (`https://uat-bi-id.boxer.co.za/realms/Boxer%20SML/...`), one configured with this service's own symmetric/asymmetric signing key for self-issued tokens — combined under a single policy scheme (`AddPolicyScheme`) that peeks at the incoming JWT's `iss` claim (without yet validating signature) and forwards the request to whichever named scheme matches. Protected endpoints authorize against the policy scheme, not either named scheme directly, so controllers don't need to know which issuer authenticated the caller.

**Alternative considered**: Have the token endpoint act as a client-credentials proxy to Keycloak instead of self-signing (Keycloak also supports the client_credentials grant natively). Rejected per the earlier clarification — this was explicitly scoped as a *self-issued* token, independent of Keycloak, presumably so this service doesn't need every machine client registered as a Keycloak client.

**Open question**: does a self-issued token carry the same authorization scope as a Keycloak-issued one, or is it deliberately more restricted (e.g., no access to the cache-removal endpoint)? Assumed identical scope across all protected V2 endpoints for this pass, per the "honored by the protected V2 endpoints" requirement — flagging in case that's too permissive for a machine credential.

### 18. New authenticated cache-removal endpoint
A new endpoint clears cached entries and requires the same OAuth2 Authorization Code Bearer token as the other protected V2 operations (`securitySchemes.OAuth2AuthorizationCodeBearer`, Keycloak realm "Boxer SML", per the real OpenAPI document). Its successful response reuses the same generic, permissive object shape as `GET /api/v1/health` (`{"type": "object", "additionalProperties": true}` — no fixed required fields), rather than introducing a new strictly-typed response schema, since a cache-clear acknowledgment carries no structured data worth formalizing.

**Alternative considered**: Reuse the existing `/cache/clear` (POST, `kind` query param) or `/cache` (DELETE, `scope` query param) operations already present in the real system instead of adding a new route. This decision does not resolve which — that's a naming/routing choice for implementation to make against the real router, not a new capability to design from scratch; the requirement here is scoped to the auth + response-shape contract for whichever route is used.

## Risks / Trade-offs

- **[Risk]** Redis unavailability at runtime → **Mitigation**: behavior follows the configured failure policy (decision 17, now attached to the reinstated Memory/Redis backend of decision 21) — `FailOpen` (default) falls back to direct database execution with the failure logged, not surfaced to the client; `FailClosed` returns a controlled `CACHE_UNAVAILABLE`/503 instead of silently skipping the cache, for deployments where serving without cache is unacceptable.
- **[Risk]** Centralized auth handler misconfiguration (wrong authority/audience) locks out all protected endpoints at once → **Mitigation**: validate the OAuth2/Keycloak configuration at startup (fail fast if authority/audience are missing when any protected route is registered) rather than discovering it per-request as scattered 401s.
- Risks specific to the multi-database-provider design (SQL dialect coverage, cache-key collision across models) are back in scope per decision 24 — ClickHouse-specific risk does not apply since ClickHouse was dropped, not reinstated.

## Migration Plan

- This change revises the `/api/v1/*` implementation in place — there is no separate old surface it must avoid touching; route/contract corrections in this pass (route prefix, response envelope, calculations) apply directly to the live routes.
- Rollout: a normal code deploy. No feature flag — the corrected contract (nested `meta`, `calculations`, snake_case request binding) ships atomically with the deploy since no external caller depends on the previous flat/broken shapes yet (unimplemented until this pass).
- Rollback: a normal code revert; no data migration or schema changes are involved.

## Open Questions

- Should `GET /api/v1/health` gain an opt-in dependency-check mode (DB/cache reachability) in this change or a follow-up? (Proposal assumes follow-up; flagged in design decision 10.)
- What is the exact final `appsettings.json` schema for per-model cache TTL overrides, if any (global `Cache` section only, vs. per-model overrides)? Proposal leaves this to implementation per the requirement doc's own note that "the exact configuration structure should be finalized during implementation."
- Should `anchor_date` affect cache-key canonicalization identically to other request fields, or does it interact with relative-date dimensions in a way that needs special normalization? Assumed identical treatment for this change. (Note: `AnchorDate` is accepted and now binds correctly per decision 25, but is not yet threaded into query compilation — no relative-date dimension resolution exists yet.)
- Is the "first two measures in declared order" count-ratio pairing (decision 27) the intended rule? Flagged as the most likely place this design guessed wrong.
- Is rate limiting (429) actually in scope for this change, or just reserved in the status-code catalog for a future change? Assumed reserved-only here.
- Should `403 Forbidden` distinguish specific authorization failure reasons (e.g., token valid but missing a required scope/claim for a given model), or is a single generic `FORBIDDEN` code sufficient for this change? Assumed generic for now — no per-model authorization rules are defined in the source requirements.

## Migration Plan (addendum)

- Auth and the error envelope are cross-cutting middleware, not per-endpoint code — wired once and applied to all protected routes without per-controller duplication.
- Swagger UI's OAuth2 client configuration is already wired against the known Keycloak realm/authority URLs (decision 22, task 8.1) — no longer blocked on an unknown identity provider.

## Post-archive addendum (2026-09-11)

Two corrections landed after this change was archived, applied directly to `openspec/specs/` (the baseline) rather than as a new change, given their size:

- **`measures` no longer auto-aggregate.** Every preparer's `PrimaryAggregation` helper (which wrapped a requested measure in its schema-suggested aggregation, e.g. `SUM`) was removed by explicit product decision: a plain `measures` entry is now selected as its raw column value, with no aggregate function applied. Aggregation is produced exclusively by requesting a named `calculations` entry — the schema's `calculations` catalog already carries the exact formula (`SUM(...)`, `COUNT(...)`, the two-input ratio) to apply. A field can be requested as both a raw `measures` entry and an aggregated `calculations` entry in the same query, as two distinct, independently-named output columns. `GROUP BY` now triggers only when `calculations` are present (an aggregate expression alongside non-aggregated dimensions), not merely when `measures` are present, since a raw measure column mixed with `GROUP BY` on unrelated dimensions would itself be invalid SQL in strict dialects.
- See `openspec/specs/semantic-query-api/spec.md`'s "Measures are selected raw, never automatically aggregated" requirement for the corrected contract, and `SqlCompilerTests.cs` for the regression coverage.
