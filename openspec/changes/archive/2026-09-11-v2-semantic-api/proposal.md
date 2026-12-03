## Why

Consumers need a stable, database-agnostic REST API — health checks, model discovery, schema introspection, and ad-hoc semantic queries — without coupling the API layer to any single database engine or cache technology. This change targets the real `/api/v1/*` surface directly (not an additive `/api/v2/*` surface layered alongside it), with a database-provider abstraction (PostgreSQL, MySQL, SQL Server, plus StarRocks) and a configuration-driven choice between in-memory and Redis caching.

**Revision history, most recent first:**
- **Final direction (this revision)**: this change targets `/api/v1/*` directly, not `/api/v2/*` — there is no separate "V2" surface layered on an unmodified V1; this *is* the V1 implementation. The `IDatabaseProvider` multi-provider abstraction (decisions 2–10, previously struck) is reinstated by explicit product decision, scoped to PostgreSQL, MySQL, and SQL Server (StarRocks is also supported via the MySQL-wire-protocol executor as a bonus, but is not the exclusive/mandatory backend). This supersedes the "match the real StarRocks/FastAPI reference system" correction below — that reference system's shape informed early decisions but no longer constrains this repo's own contract, which is what the pasted `/api/v1/*` request/response spec (health, models, schema, query, filter syntax) directly describes.
- **Superseded correction**: an earlier pass concluded the real system was a FastAPI/StarRocks single-engine service and struck the multi-provider abstraction as out of scope. That conclusion is no longer operative for this repo's own API contract (see Final direction above), though the `cache-provider-abstraction` (Memory + Redis) work it reinstated remains correct and unaffected.

## What Changes

- `GET /api/v1/health`: liveness check independent of the configured database provider(s), never touches the query/schema pipeline.
- `GET /api/v1/models`: returns configured semantic models as `{ models: [{ name, description }] }`, discovered dynamically per configured database server (Cube.js-style), not a static config list.
- `GET /api/v1/models/{name}/schema`: returns `{ name, dimensions, measures, calculations }` for a named model — dimensions/measures classified from column data type, calculations derived per decision 20 (single-column suggested aggregations) and decision 24 below (two-column count-ratio), 404 for unknown models, controlled errors on connection failure. (`required_filters` was dropped from the response per decision 35 — it was always an empty placeholder.)
- `POST /api/v1/query`: accepts a `QueryRequest` (`model`, `dimensions`, `measures`, `calculations`, `filters`, `order_by`, `limit`, `offset`, `anchor_date`), validates it against the resolved model's schema (including calculation names), compiles a provider-specific parameterized SQL statement (now including calculation expressions), executes it, and returns the nested `QueryResponse` contract: top-level `model`/`columns`/`rows`/`row_count`/`timings`/`sql`, plus a `meta` object (`timestamp`, `model_was_cached`, `result_cache_hit`, `result_cache_key`, `active_refs`, `federated`, `federation_source_models`, `warnings`, `limit`, `offset`, `has_more`).
- `IDatabaseProvider` abstraction (already implemented: `Data/PostgreSql`, `Data/MySql`, `Data/SqlServer`), resolved per configured server via `DatabaseProviderResolver`, with model/database discovery rather than a static per-model registry.
- `ICacheProvider`-equivalent abstraction (already implemented: `Caching/MemoryCacheBackend`, `Caching/RedisCacheBackend`), selected via configuration, caching the model list, per-model schemas, and query results with keys that fully isolate distinct models/queries (now including `calculations` in the query cache-key payload).
- Configuration-driven wiring in `appsettings.json` for database server connections (provider, connection string) and cache provider settings, with secrets kept out of source and out of API/error responses.
- Parameterized query execution and schema-validated field/operator/calculation names to prevent SQL injection across all providers.
- OAuth 2.0 Authorization Code Bearer authentication (Keycloak realm "Boxer SML") plus a self-issued client-credentials alternative, on `/api/v1/models`, `/api/v1/models/{name}/schema`, `/api/v1/query`, and the cache-removal endpoint; `/api/v1/health` and `/api/v1/token` remain public. Tokens are accepted only via the `Authorization: Bearer` header, never as a query-string parameter.
- Standard error envelope `{ error: { code, message, details, request_id } }` with a full HTTP status-code mapping, a correlation/request ID surfaced on every response and error body, server-side-only exception logging, and a configurable cache-failure policy (fail-open vs fail-closed).
- **This session's delta** (see design.md decisions 24–27 for detail): fixed `QueryRequest` JSON binding (`order_by`/`anchor_date`/`calculations` were silently dropped under ASP.NET Core's default camelCase policy, which doesn't bridge to snake_case); added `calculations` end-to-end (request field, schema-based validation, join-plan table inclusion, SQL compilation in all three dialects, cache-key inclusion); added the two-column count-ratio calculation kind; reshaped `QueryResponse` from a flat DTO to the nested `model`/`sql`/`meta` contract above; enforced the documented `limit` default (1000) and max (10000).

## Capabilities

### New Capabilities
- `semantic-health-api`: health endpoint contract and provider-independent liveness behavior.
- `semantic-models-api`: models listing endpoint, sourced from configured databases.
- `semantic-schema-api`: per-model dimension/measure/calculation catalog retrieval endpoint.
- `semantic-query-api`: query endpoint — request validation, nested filter/order/pagination/calculation semantics, response contract, timings, and cache-hit/miss reporting.
- `api-authentication`: centralized OAuth 2.0 Authorization Code Bearer validation for protected endpoints, header-only token acceptance, OpenAPI security-scheme declaration.
- `api-error-handling`: standard error envelope, HTTP status-code catalog, correlation/request ID propagation, non-leaking error/log content rules shared by all endpoints.
- `cache-removal-api`: authenticated endpoint to clear cached entries, responding with the same generic object shape as the health endpoint.
- `cache-provider-abstraction`: Memory and Redis cache backends, selected and configured (connection details, TTL) via application configuration, with cache keys scoped so no two models/queries collide.
- `api-token-issuance`: a client-credentials token endpoint for machine-to-machine access, issuing self-signed bearer tokens with a 1-hour default expiry (configurable), honored as an alternative to Keycloak-issued tokens.

### Modified Capabilities
- None — capability names are unchanged; their route prefix and contract details are corrected in place (see each `specs/<capability>/spec.md`).

## Impact

- REST controllers/endpoints under `/api/v1/*` (already implemented: Health, Models, Query, Cache, Token controllers).
- Application services: Model Service, Schema Service, Query Service, plus the query/semantic compilation layer (`Query/`) — already implemented; this session added calculation support throughout.
- Provider abstraction layer with PostgreSQL, MySQL, and SQL Server implementations (already implemented; StarRocks supported via the MySQL executor). No ClickHouse implementation exists or is currently planned.
- Cache abstraction layer with Memory, Redis, and Null backends (already implemented).
- `appsettings.json`: `Databases:Servers[]` (provider, connection string) and `Cache` (provider, connection string/instance name, TTL, failure policy) — already implemented.
