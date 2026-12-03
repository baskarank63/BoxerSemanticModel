## Context

Two error contracts exist for this API right now: the one actually running (`{error:{code,message,details,request_id}}`, UPPER_SNAKE codes, verified live) and the one this change targets (`{detail,sql,code}`, snake_case codes, did-you-mean suggestions). This is a breaking wire-format change to every error response from every endpoint. No versioning scheme (`/api/v2/*`, an `Accept` header variant, etc.) is introduced to run both shapes side by side — the decision (matching how the original `/api/v2` → `/api/v1` correction in the archived change worked) is that this repo's `/api/v1/*` contract *is* whatever the current spec says, and the spec is what's changing. Existing callers of the old shape break; there is exactly one contract at any point in time.

## Goals / Non-Goals

**Goals:** flat `{detail, sql, code}` body; snake_case code vocabulary; `sql` populated only for post-compilation execution failures; did-you-mean suggestions on unknown-field errors.

**Non-Goals:** adding API versioning/content negotiation to run old and new shapes simultaneously; changing HTTP status codes, the `X-Request-Id` header, logging behavior, or the cache-failure-policy behavior — all already correct per the existing spec and independent of the body shape.

## Decisions

### Decision 1: Drop `error.request_id` from the body; keep the `X-Request-Id` header as the sole carrier

The target shape has no room for a request ID (`{detail, sql, code}` is exhaustive). The existing "Every request carries a correlation/request identifier" requirement already mandates the `X-Request-Id` response header on every response, error or not, and that requirement is untouched by this change. So the request ID doesn't disappear — it moves from being duplicated in both places to living only in the header, which was always the primary, always-present carrier anyway (the header is on *every* response; the old `error.request_id` only existed on errors).

**Alternative considered:** append the request ID onto `detail` as free text (e.g. `"... (request_id: abc123)"`). Rejected — `detail` is documented as "human-readable; show it directly in dev tools," and mixing a correlation ID into that string means every consumer that displays `detail` verbatim leaks an ID into the UI. The header is the correct channel for tooling that wants to correlate; a human reading `detail` doesn't need it inline.

### Decision 2: `sql` is populated only on `query_execution_failed` and `db_timeout`

These are the only two failure points that occur *after* `provider.Prepare()` succeeds (see `QueryService.ExecuteAsync`, `src/BoxerSemanticModel/Services/QueryService.cs:75-83` — compilation happens, then execution is attempted against the two live exception types thrown by each dialect's `*QueryExecutor.ExecuteQueryAsync`). Every other error path — validation errors, model-not-found, auth errors, database/cache unavailable before a query was even compiled — has no compiled SQL to show, or the failure has nothing to do with what would have been compiled. `sql` stays `null` there, matching the target doc's own description ("populated on 400/500 when the engine got far enough to compile but failed at execution time").

Mechanically: `PostgreSqlQueryExecutor`/`MySqlQueryExecutor`/`SqlServerQueryExecutor` already have `query.Sql` in scope at the exact point they currently throw `QueryExecutionFailedException(ex)` / `QueryTimeoutException()` (`PostgreSqlQueryExecutor.cs:171-178`). Both exception types gain a `string sql` constructor parameter; each executor passes `query.Sql` through. `ErrorMapper.Map` reads it onto `MappedError.Sql`, which `ExceptionHandlingMiddleware` writes into the response body's `sql` field for those two cases and `null` for everything else — `MappedError.Sql` simply defaults to `null` for every other exception type in the `switch`.

### Decision 3: Did-you-mean suggestions — edit distance over the resolved model's real field names, appended to `detail` only above a similarity threshold

`QueryValidator.Validate` already has the resolved `ModelSchema` in hand at the exact point it throws `UnknownDimension`/`UnknownMeasure`/`UnknownCalculation`/`UnknownFilterField` (`Query/QueryValidator.cs:17-31,55-57`). The known-name universe for a suggestion is: all dimension names + all measure names (for `unknown_dimension`/`unknown_measure`/`unknown_field`), or all calculation names from `SchemaCatalogBuilder.Build(schema).Calculations` (for `unknown_calculation`) — matched against whichever list corresponds to what the caller was trying to reference, not a merged pool, since suggesting a measure name for a mistyped dimension would be a worse experience than no suggestion at all.

Algorithm: plain Levenshtein edit distance (no library needed — it's ~20 lines, and this codebase has no existing fuzzy-matching dependency to reuse). Threshold: suggest the closest name only when its distance is `<= max(2, floor(length(input) * 0.4))` — i.e. allow proportionally more typos on longer names, but cap it so a wildly wrong short name doesn't get a nonsense suggestion. This mirrors the one worked example in the target doc (`sales.sell_excl_typo` → `sales.sell_excl_ty`, distance 2 on an 18-character name) without hand-tuning a threshold that only fits that single example. When no candidate is within threshold, `detail` is just the plain "does not exist in the model" message — no suggestion clause, no forced/misleading nearest-match.

**Alternative considered:** a real fuzzy-matching library (e.g. `FuzzySharp`). Rejected — adds a dependency for a same-file, well-understood algorithm; Levenshtein over a few dozen field names per model has no performance concern worth a library.

## Code rename map (full)

| Old (UPPER_SNAKE) | New (snake_case) |
|---|---|
| `INVALID_DIMENSION` | `unknown_dimension` |
| `INVALID_MEASURE` | `unknown_measure` |
| `INVALID_CALCULATION` | `unknown_calculation` |
| `INVALID_FILTER` | `unknown_field` |
| `INVALID_FILTER_OPERATOR` | `invalid_filter_operator` |
| `INVALID_FILTER_GROUP` | `invalid_filter_group` |
| `NO_JOIN_PATH` | `no_join_path` |
| `BAD_REQUEST` | `bad_request` |
| `MODEL_NOT_FOUND` | `model_not_found` |
| `AUTHENTICATION_REQUIRED` | `authentication_required` |
| `FORBIDDEN` | `forbidden` |
| `INVALID_CLIENT_CREDENTIALS` | `invalid_client_credentials` |
| `DATABASE_UNAVAILABLE` | `database_unavailable` |
| `CACHE_UNAVAILABLE` | `cache_unavailable` |
| `QUERY_TIMEOUT` | `db_timeout` |
| `QUERY_EXECUTION_FAILED` | `query_execution_failed` |
| `INTERNAL_SERVER_ERROR` | `internal_server_error` |

Status-code-per-code mapping (`ErrorMapper.StatusCodeFor` for `QueryValidationException` codes, plus the fixed mappings for the other exception types) is unchanged — only the string values change, not which HTTP status each one produces. `400 bad_request` (malformed JSON / wrong JSON type) is a separate path — ASP.NET's own model-binding failure, handled before the controller action runs, not through `QueryValidationException`. Bringing that path onto the same `{detail, sql, code}` shape (it currently returns raw `ProblemDetails`) requires a custom `InvalidModelStateResponseFactory`, listed as its own task since it's a different wiring point than the exception middleware.
