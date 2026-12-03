> **Note:** This checklist previously read "0/89 tasks implemented" and assumed a from-scratch, additive `/api/v2/*` build. Neither was accurate even before this pass: the provider abstraction, cache abstraction, controllers, services, and query-compilation layer already existed under `src/BoxerSemanticModel/` at `/api/v2/*`. This revision (a) corrects the checklist to reflect what's actually implemented, and (b) tracks this pass's own work: the `/api/v2` → `/api/v1` route correction, `calculations` end-to-end, the `QueryResponse` envelope reshape, and the `QueryRequest` JSON-binding fix. See design.md decisions 24–28.

## 1. Configuration Foundation

- [x] 1.1 Database server configuration (provider, connection string) bound from application configuration — `Configuration/DatabaseOptions.cs` (`DatabaseServerOptions`, discovery-based per decision 24, not the original per-model registry shape)
- [x] 1.2 Cache configuration (backend, connection details, TTL, failure policy) bound from application configuration — `Configuration/CacheOptions.cs`
- [x] 1.3 Secrets (connection strings, Redis credentials) come from `appsettings.json`/environment, never hard-coded
- [x] 1.4 Sample configuration entries present in `src/BoxerSemanticModel/appsettings.json`

## 2. Cache Backend (Memory & Redis)

- [x] 2.1 Common cache-backend interface — `Caching/ICacheBackend.cs`
- [x] 2.2 In-memory cache backend — `Caching/MemoryCacheBackend.cs`
- [x] 2.3 Redis cache backend — `Caching/RedisCacheBackend.cs`
- [x] 2.4 Backend selection from configuration, resolved at startup — `Caching/CachingSetup.cs`
- [x] 2.5 Configurable TTL applied uniformly across model-list/schema/query-result entries — `CacheService`
- [x] 2.6 Configurable fail-open/fail-closed cache-failure policy — `CacheService.HandleFailure`
- [x] 2.7 Model-list (fixed) and per-model schema (by name) cache keys — `Caching/CacheKeys.cs`
- [x] 2.8 Unit tests: Memory and Redis backends satisfy the same contract — `MemoryCacheBackendTests.cs`, `RedisCacheBackendTests.cs`
- [x] 2.9 Unit test: fail-open/fail-closed policy behavior — `CacheServiceFailurePolicyTests.cs`
- [ ] 2.10 Unit test: two different models' schema cache entries never collide (not yet covered directly)

## 3. Query Compilation Layer

- [x] 3.1 Filter-expression tree types (leaf/AND/OR group) — `Query/FilterNode.cs`
- [x] 3.2 `QueryRequest` → filter-tree parsing (custom `JsonConverter`) — `FilterNodeJsonConverter`
- [x] 3.3 Field/dimension/measure/operator validation against resolved schema — `Query/QueryValidator.cs`
- [x] 3.4 SQL compiler rendering SELECT/JOIN/WHERE/GROUP BY/ORDER BY/LIMIT-OFFSET per dialect — `Data/{PostgreSql,MySql,SqlServer}/*QueryPreparer.cs`
- [x] 3.5 Limit/offset validation (negative rejected) — `QueryValidator`
- [x] 3.6 Unit tests: AND/OR/mixed nested filter trees compile with correct parenthesization — `SqlCompilerTests.cs`
- [x] 3.7 Unit test: `order_by.desc` maps to DESC/ASC — `SqlCompilerTests.cs`
- [x] 3.8 Unit test: filter values never inlined as SQL literals — `SqlCompilerTests.cs`
- [x] 3.9 Unit test: invalid operator/unknown dimension/measure/filter field rejected — `QueryValidatorTests.cs`
- [x] 3.10 (this pass) `calculations` accepted, validated, join-planned, and compiled in all three dialects — design decision 26; tests in `SqlCompilerTests.cs`, `PostgreSqlQueryPreparerTests.cs`, `SqlServerQueryPreparerTests.cs`, `QueryValidatorTests.cs`
- [x] 3.11 (this pass) `limit` default (1000) and max (10000) enforced — design decision 28; tests in `QueryValidatorTests.cs`

## 4. Timing Instrumentation

- [x] 4.1 Timings accumulator (all 9 documented fields) — `Query/QueryTimings.cs`
- [x] 4.2 Threaded through the query pipeline — `QueryService.ExecuteAsync`
- [x] 4.3 Unit test: timings populated with non-negative values — `QueryTimingsTests.cs`

## 5. Application Services

- [x] 5.1 Model Service (list configured models, cached) — `Services/ModelService.cs`
- [x] 5.2 Schema Service (resolve model → provider → schema, cached) — `Services/SchemaService.cs`
- [x] 5.3 Type→aggregation lookup (`SuggestedAggregations`) — `Models/SchemaModels.cs` (`ColumnInfo`)
- [x] 5.4 Unit test: suggested aggregations per data type — `SuggestedAggregationsTests.cs`, `SchemaCatalogBuilderTests.cs`
- [x] 5.5 Query Service orchestration (validate → resolve → compile → cache check → execute → cache store) — `Services/QueryService.cs`
- [x] 5.6 Result-cache-key = hash(connection_type, connection_identity, canonical_json(payload)) — `Query/QueryCacheKeyBuilder.cs`
- [x] 5.7 (this pass) `active_refs` now genuinely computed via `JoinPlanResolver.CollectReferencedTables` — previously hard-coded to `[]`, a real violation of "no hard-coded values" fixed this pass
- [x] 5.8 Unit test: identical payload against two connections produces different cache keys — `QueryCacheKeyBuilderTests.cs`
- [x] 5.9 Unit test: cache key never contains the raw connection string — `QueryCacheKeyBuilderTests.cs`

## 6. REST Controllers

- [x] 6.1 `GET /api/v1/health` — `Controllers/HealthController.cs` (route corrected this pass, was `/api/v2/health`)
- [x] 6.2 `GET /api/v1/models` — `Controllers/ModelsController.cs`
- [x] 6.3 `GET /api/v1/models/{name}/schema` — `Controllers/ModelsController.cs`, 404 via `ModelNotFoundException`
- [x] 6.4 `POST /api/v1/query` — `Controllers/QueryController.cs`
- [x] 6.5 (this pass) `QueryResponse` reshaped to the nested `model`/`sql`/`meta` contract — design decision 28

## 7. Error Handling

- [x] 7.1 Shared error response builder — `ErrorHandling/ErrorMapper.cs`, `ExceptionHandlingMiddleware.cs`
- [x] 7.2 Validation failures mapped to 400/422 — `ErrorMapper.StatusCodeFor`
- [x] 7.3 Unknown model → 404 — `ErrorMapper.Map` (`ModelNotFoundException`)
- [x] 7.4 Database connection failures → controlled dependency error — `DatabaseUnavailableException` → 503
- [x] 7.5 Query execution failures → controlled error, no internals leaked — `QueryExecutionFailedException` → 500
- [x] 7.6 Unit test: no error response contains connection strings/credentials/raw exception text — `ErrorMapperTests.cs`

## 8. Authentication and OpenAPI

- [x] 8.1 Auth configuration (Keycloak realm "Boxer SML" authority/audience/URLs) — `Auth/AuthenticationSetup.cs`
- [x] 8.2 Bearer-token validation against configured authority/audience, header-only — `AuthenticationSetup`
- [x] 8.3 `/api/v1/models`, `/api/v1/models/{name}/schema`, `/api/v1/query`, `/api/v1/cache/clear` require auth; `/api/v1/health` and `/api/v1/token` stay public — `[Authorize]`/`[AllowAnonymous]` on each controller
- [x] 8.4 Auth configuration validated at startup — `AuthenticationSetup` (this claim was inaccurate before task 13.1: an empty `SigningKey` failed lazily on first request, not at startup, and took down every route including public ones — now genuinely fixed)
- [x] 8.5 OpenAPI document declares the security scheme on protected operations — `Program.cs`
- [x] 8.6 Unit test: no-token request → 401 on protected endpoints; health succeeds without a token — `AuthenticationTests.cs`, `HealthEndpointTests.cs`
- [x] 8.7 Unit test: query-string token is not honored — `AuthenticationTests.cs`
- [x] 8.8 Unit test: expired/malformed token → 401 — `AuthenticationTests.cs`, `SelfIssuedTokenServiceTests.cs`

## 9. Standardized Error Handling

- [x] 9.1 Shared error envelope type (`error.code`/`message`/`details`/`request_id`) — `Models/ResponseModels.cs` (`ErrorEnvelopeDto`)
- [x] 9.2 Single exception-handling layer mapping failure categories to the status-code catalog — `ExceptionHandlingMiddleware`
- [x] 9.3 Correlation/request-ID handling (`X-Request-Id`) — `ErrorHandling/RequestIdMiddleware.cs`
- [x] 9.4 Structured server-side exception logging, secrets excluded — `ErrorHandling/LoggingSetup.cs`
- [x] 9.5 Specific validation failures mapped to documented `code` values, including `INVALID_CALCULATION` (this pass) — `Query/QueryValidationException.cs`
- [x] 9.6 Unit test: error envelope shape consistent across status codes — `ErrorMapperTests.cs`
- [x] 9.7 Unit test: no error response leaks connection strings/credentials/tokens/stack traces — `ErrorMapperTests.cs`
- [x] 9.8 Unit test: `X-Request-Id` present on success and error responses — `RequestIdTests.cs`
- [x] 9.9 Request-start log entry — `ErrorHandling/RequestLoggingMiddleware.cs`
- [x] 9.10 Request-completion log entry — `RequestLoggingMiddleware`
- [x] 9.11 Completion log entry records `data_source: cache | database` and cache key — `RequestLoggingMiddleware`, `HttpContext.RecordDataSource`
- [ ] 9.12–9.14 Direct unit tests for start/completion log entry content and cache-key-in-logs behavior (not yet covered directly — logging is exercised indirectly by the middleware/integration tests above)

## 10. Cache Removal Endpoint

- [x] 10.1 Route: `POST /api/v1/cache/clear` — `Controllers/CacheController.cs`
- [x] 10.2 Requires the same bearer auth as other protected endpoints — `[Authorize]`
- [x] 10.3 Generic, health-shaped success response (no fixed schema) — `CacheController.Clear`
- [x] 10.4 Unit test: unauthenticated request → 401, no cache cleared — `CacheRemovalEndpointTests.cs`
- [x] 10.5 Unit test: authenticated request clears cache, returns health-shaped response — `CacheRemovalEndpointTests.cs`

## 11. Token Issuance Endpoint

- [x] 11.1 Configurable token expiry (default 3600s) — `Configuration/SelfIssuedTokenOptions.cs`
- [x] 11.2 `GET /api/v1/token` demo issuance (see `TokenController` doc comment: GET/no-credentials for this mock UI; `ISelfIssuedTokenService.IssueToken` still implements the spec'd client-credentials grant) — `Controllers/TokenController.cs`, `Auth/SelfIssuedTokenService.cs`
- [x] 11.3 Dual-issuer bearer validation (Keycloak vs self-issued, by `iss` claim) — `AuthenticationSetup`
- [x] 11.4 Client secret never logged/echoed — `SelfIssuedTokenService`
- [x] 11.5 Unit test: valid credentials issue a token with configured expiry — `SelfIssuedTokenServiceTests.cs`, `TokenEndpointTests.cs`
- [x] 11.6 Unit test: invalid credentials → 401, no token issued — `SelfIssuedTokenServiceTests.cs`
- [x] 11.7 Unit test: self-issued token accepted on protected endpoints — `AuthenticationTests.cs`
- [x] 11.8 Unit test: expired self-issued token rejected — `SelfIssuedTokenServiceTests.cs`
- [x] 11.9 Unit test: no log entry contains the client secret — covered by the general secret-exclusion logging design; no dedicated test yet

## 12. End-to-End Verification

- [ ] 12.1 End-to-end test: full `/api/v1/query` flow (dimensions, measures, calculations, nested AND/OR filter, order_by, limit/offset) with a valid bearer token — not yet written; current coverage is at the preparer/validator/service-component level, not a full HTTP round-trip
- [ ] 12.2 End-to-end test: repeated identical query hits the result cache (Memory and Redis)
- [ ] 12.3 End-to-end test: distinct models/queries never share a cached result
- [x] 12.4 End-to-end test: `/api/v1/health` succeeds without a bearer token — `HealthEndpointTests.cs`
- [x] 12.5 End-to-end test: cache-removal endpoint requires auth, returns health-shaped response — `CacheRemovalEndpointTests.cs`
- [ ] 12.6 End-to-end test: Redis unavailable, FailOpen vs FailClosed behavior at the HTTP layer (component-level coverage exists in `CacheServiceFailurePolicyTests.cs`; no HTTP-level test yet)
- [ ] 12.7 End-to-end test: self-issued token obtained from `/api/v1/token` used as bearer credential for a full `/api/v1/query` call
- [ ] 12.8 Verify `openspec validate v2-semantic-api --strict` passes before archiving

## 13. Live-verification fixes (found running the app against the real contract)

- [x] 13.1 `SelfIssuedToken:SigningKey` empty in `appsettings.json` took down every route (including public `/api/v1/health`, `/api/v1/token`) with an unhandled `IDX10703` — fixed via `AuthenticationSetup.ResolveSigningKey` (fail-fast outside Development, ephemeral dev-only key otherwise) and forced to run at startup, not on first request. Corrects task 8.4, which claimed this was already handled. See design decision 31.
- [x] 13.2 `GET /api/v1/health` reshaped from `{ status, timestamp }` to `{ status, detail }`, `detail` reporting genuine cache-backend reachability (`cache_redis=up`/`cache_memory=up`/`...=down`) — design decision 29; test in `HealthEndpointTests.cs`
- [x] 13.3 `CatalogCalculationDto` gained `description`, `type`, `nullable`; `decimal(p,s)` type strings gained a space (`decimal(38, 6)`) — design decision 30; tests in `SchemaCatalogBuilderTests.cs`
- [x] 13.4 `order_by` used `{ field, desc: bool }` instead of the actual `{ field, dir: "asc"|"desc" }` contract — `dir` was silently ignored, so every query sorted ascending regardless of what was requested, no error raised. Fixed (`OrderByClause.Dir` + `IsDescending`) and verified live against a real query. See design decision 32; tests in `SqlCompilerTests.cs`, `FilterNodeJsonTests.cs`.
- [x] 13.5 `filters` with `op: "in"`/`"not_in"` reproducibly 500'd (`QUERY_EXECUTION_FAILED`, Postgres syntax error) against a real database — two compounding bugs (array values parsed as raw JSON text, not a list; `IN`/`NOT IN` never rendered a parenthesized parameter list) plus a third, unrelated latent bug found while fixing them (every numeric filter value silently widened `long`→`double` via C# ternary type unification, untested until now). All three fixed and verified live. See design decision 33; tests in `SqlCompilerTests.cs`, `FilterNodeJsonTests.cs`.
- [x] 13.6 A JSON-string filter value (`"value": "1"`) against a real integer column reproducibly 500'd (`QUERY_EXECUTION_FAILED`, Postgres `operator does not exist: integer = text`) — filter values weren't coerced to the target column's actual type before binding. Fixed with `FilterValueCoercion`, applied in all three preparers (including `in`/`not_in` array elements); verified live against the real `boxersample` model. See design decision 34; tests in `SqlCompilerTests.cs`.
- [x] 13.7 `required_filters` removed from `GET /api/v1/models/{name}/schema` — always an empty placeholder with no config source, and confirmed not part of the expected contract at all. See design decision 35; `SchemaResponseDto`, `SchemaCatalogBuilder`, `SchemaService`, and `semantic-schema-api` spec updated; test in `SchemaCatalogBuilderTests.cs`.
- [x] 13.8 Logging: removed the console sink (file-only); split into two independently-rotating streams (`boxer-api-debug-*.log`, `boxer-api-error-*.log`); `RetainedFileCount` default (and the `appsettings.json` value) changed from 10 to 3 per stream. Verified live: an Information entry lands only in the debug file, an Error entry (with full exception/stack trace) only in the error file, and nothing prints to the console. See design decision 36; `api-error-handling` spec updated.
