## Why

The `api-error-handling` spec's error envelope — `{ "error": { "code", "message", "details", "request_id" } }` with UPPER_SNAKE codes like `INVALID_MEASURE` — is what's actually implemented and was verified live against the running API (`422 INVALID_DIMENSION`/`INVALID_MEASURE`/`INVALID_CALCULATION`, `404 MODEL_NOT_FOUND`, `401 AUTHENTICATION_REQUIRED`, etc., all confirmed by hitting `/api/v1/query` directly).

A different target contract has been circulating for this API — a `{ "detail", "sql", "code" }` shape, with snake_case codes (`unknown_measure`, `db_timeout`) and "Did you mean 'x'?" suggestions on unknown-field errors. Consumers built against that shape will fail against the current envelope (different top-level keys, different code casing, no suggestion text, `sql` never populated). This change moves the real spec and implementation onto that target shape.

## What Changes

- Error envelope becomes `{ "detail": "<human-readable>", "sql": "<string|null>", "code": "<snake_case>" }` — flat, not nested under an `error` key. `details` (the per-field array) and the separate `error.request_id` field are dropped from the body; the request ID remains available via the existing `X-Request-Id` response header (already required by a separate, unaffected requirement) rather than being duplicated into the error body.
- All error codes are renamed from UPPER_SNAKE to snake_case, and several are renamed to match the target vocabulary, not just re-cased:
  - `INVALID_DIMENSION` → `unknown_dimension`, `INVALID_MEASURE` → `unknown_measure`, `INVALID_CALCULATION` → `unknown_calculation`, `INVALID_FILTER` → `unknown_field` (covers both filter-field and order-by-field lookups, which share one failure mode today)
  - `INVALID_FILTER_OPERATOR` → `invalid_filter_operator`, `INVALID_FILTER_GROUP` → `invalid_filter_group`, `NO_JOIN_PATH` → `no_join_path`, `BAD_REQUEST` → `bad_request`, `MODEL_NOT_FOUND` → `model_not_found`
  - `AUTHENTICATION_REQUIRED` → `authentication_required`, `FORBIDDEN` → `forbidden`, `INVALID_CLIENT_CREDENTIALS` → `invalid_client_credentials`
  - `DATABASE_UNAVAILABLE` → `database_unavailable`, `CACHE_UNAVAILABLE` → `cache_unavailable`, `QUERY_TIMEOUT` → `db_timeout`, `QUERY_EXECUTION_FAILED` → `query_execution_failed`, `INTERNAL_SERVER_ERROR` → `internal_server_error`
- `sql` is populated (instead of always `null`) specifically when the query compiled successfully but failed during execution against the database — i.e. on `query_execution_failed` and `db_timeout` — using the exact compiled SQL text the engine attempted to run. It stays `null` on every validation-time error (unknown field, bad operator, etc.), since those never reach compilation, and on infrastructure errors that occur before/without a compiled statement (auth, model-not-found, database/cache unavailable).
- When a request references an unknown `dimension`/`measure`/`calculation`/filter or order-by field, the system computes the closest real name from the resolved model's known fields (dimensions + measures + calculation names) by edit distance, and appends a `Did you mean '<closest match>'?` clause to `detail` when a sufficiently close match exists (no suggestion is appended when nothing is close enough to be useful).
## Capabilities

### Modified Capabilities
- `api-error-handling`: error envelope shape, error code vocabulary/casing, and the two new behaviors (did-you-mean suggestions, sql-on-execution-failure) — see `specs/api-error-handling/spec.md` in this change for the full delta. Every other requirement in that spec (status-code-per-category mapping, no-leaking-secrets, logging, request-ID header, cache failure policy) is unaffected and carries forward unchanged.

## Impact

- `src/BoxerSemanticModel/Models/ResponseModels.cs`: `ErrorBodyDto`/`ErrorEnvelopeDto` replaced by a single flat `ErrorResponseDto { detail, sql, code }`.
- `src/BoxerSemanticModel/ErrorHandling/ExceptionHandlingMiddleware.cs`: writes the new flat body; drops `request_id` from the body (header-only now).
- `src/BoxerSemanticModel/ErrorHandling/ErrorMapper.cs`: `MappedError` gains an `Sql` field; every code string is renamed.
- `src/BoxerSemanticModel/Query/QueryValidationException.cs`: static factory codes renamed to snake_case; `UnknownDimension`/`UnknownMeasure`/`UnknownCalculation`/`UnknownFilterField` gain a `ModelSchema`/known-names parameter so they can compute a suggestion.
- `src/BoxerSemanticModel/Query/QueryValidator.cs`: passes the resolved schema's known field/calculation names through to the unknown-field exception factories so suggestions can be computed.
- New: a small edit-distance suggestion helper (e.g. `Query/DidYouMeanSuggester.cs`).
- `src/BoxerSemanticModel/Data/{PostgreSql,MySql,SqlServer}/*QueryExecutor.cs`: `QueryExecutionFailedException`/`QueryTimeoutException` constructors gain a `sql` parameter; each executor's catch blocks pass `query.Sql`.
- `src/BoxerSemanticModel/Data/IDatabaseProvider.cs` (or wherever these exceptions live): exception classes updated to carry `Sql`.
- `src/BoxerSemanticModel/Auth/AuthenticationSetup.cs`: `OnUnauthorized`/`OnForbidden` handlers write the new flat body instead of `ErrorEnvelopeDto`.
- `tests/BoxerSemanticModel.Tests/ErrorHandling/ErrorMapperTests.cs` and any test asserting on `error.code`/`error.message`/`error.details` across the suite: updated to the new shape and codes.
- `samples/queries/README.md`'s "Errors and status codes" section: rewritten to describe the new shape once implemented (tracked as a task here since it currently documents the *old*, still-live behavior).
