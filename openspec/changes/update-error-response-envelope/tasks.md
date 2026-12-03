## 1. Response shape

- [x] 1.1 Replace `ErrorBodyDto`/`ErrorEnvelopeDto` in `Models/ResponseModels.cs` with a single flat `ErrorResponseDto(string Detail, string? Sql, string Code)` (JSON property names `detail`/`sql`/`code`)
- [x] 1.2 Update `MappedError` in `ErrorHandling/ErrorMapper.cs` to `record MappedError(int StatusCode, string Code, string Detail, string? Sql = null)` — drop `Field` (no longer surfaced in the body; suggestion text is folded into `Detail` instead, see 3.x)
- [x] 1.3 Update `ExceptionHandlingMiddleware.cs` to serialize `new ErrorResponseDto(mapped.Detail, mapped.Sql, mapped.Code)` — stop including `request_id` in the body; keep setting the `X-Request-Id` header exactly as today (unaffected requirement)
- [x] 1.4 Update `Auth/AuthenticationSetup.cs`'s `OnChallenge`/`OnForbidden` handlers to write the new flat shape instead of `ErrorEnvelopeDto`/`ErrorBodyDto`

## 2. Code rename

- [x] 2.1 Rename every code string per the design.md rename map, across: `Query/QueryValidationException.cs` static factories, `ErrorHandling/ErrorMapper.cs`'s exception-type switch, `Auth/AuthenticationSetup.cs` (`authentication_required`/`invalid_token`/`forbidden`) — `Caching/CacheService.cs` and `Auth/InvalidClientCredentialsException.cs` never held the code string themselves (only `ErrorMapper` did), so nothing to change there
- [x] 2.2 Merge `UnknownFilterField` (was `INVALID_FILTER`) to also cover order-by field lookups under the single `unknown_field` code (same exception type/call site in `QueryValidator.cs`, confirmed)

## 3. Did-you-mean suggestions

- [x] 3.1 Add `Query/DidYouMeanSuggester.cs`: Levenshtein distance + the `max(2, floor(len*0.4))` threshold from design.md Decision 3; returns the closest candidate name or `null`
- [x] 3.2 Thread the resolved `ModelSchema`'s known dimension/measure names and (for calculations) `SchemaCatalogBuilder.Build(schema).Calculations` names into `QueryValidationException.UnknownDimension/UnknownMeasure/UnknownCalculation/UnknownFilterField` so each can call the suggester against the *matching* candidate list (not a merged pool) and append `" Did you mean '<x>'?"` to the message when a candidate is found
- [x] 3.3 Update call sites in `Query/QueryValidator.cs` to pass the schema-derived name lists through
- [x] 3.4 Unit tests: exact reproduction of the target doc's worked example (`DidYouMeanSuggesterTests.Suggest_ReproducesTheDocumentedWorkedExample`, `QueryValidatorTests.UnknownMeasure_WithACloseTypo_SuggestsTheRealMeasureName`); no-close-match case produces no suggestion clause; a dedicated candidate-list test confirms suggestions come from the right pool

## 4. `sql` on post-compilation failures

- [x] 4.1 Add a `string Sql` constructor parameter to `QueryExecutionFailedException` and `QueryTimeoutException` (`Data/IDatabaseProvider.cs`)
- [x] 4.2 Update all three executors (`Data/PostgreSql/PostgreSqlQueryExecutor.cs`, `Data/MySql/MySqlQueryExecutor.cs`, `Data/SqlServer/SqlServerQueryExecutor.cs`) to pass `query.Sql` when throwing either exception
- [x] 4.3 `ErrorMapper.Map` reads `.Sql` off those two exception types onto `MappedError.Sql`; every other case in the switch leaves `Sql` as `null` (the record default)
- [x] 4.4 Unit tests: `ErrorMapperTests.QueryExecutionFailed_SurfacesTheCompiledSqlThatWasAttempted`, `QueryTimeout_SurfacesTheCompiledSqlThatWasAttempted`, `ValidationError_NeverSurfacesSql`

## 5. The `400` model-binding path (malformed JSON / wrong JSON type)

- [x] 5.1 Registered a custom `ApiBehaviorOptions.InvalidModelStateResponseFactory` in `Program.cs` so ASP.NET's default `ProblemDetails` 400 response is replaced with `{detail, sql: null, code: "bad_request"}`
- [x] 5.2 Integration tests: `QueryErrorResponseTests.MalformedJsonBody_ReturnsTheFlatErrorShape_NotProblemDetails`, `WrongJsonType_ReturnsTheFlatErrorShape_NotProblemDetails`

## 6. Tests

- [x] 6.1 Updated `tests/BoxerSemanticModel.Tests/ErrorHandling/ErrorMapperTests.cs` for the new `MappedError` shape and every renamed code
- [x] 6.2 Swept the rest of the suite (`QueryValidatorTests.cs`, `JoinPlanResolverTests.cs`, `AuthenticationTests.cs`, `RequestIdTests.cs`) for old-shape/UPPER_SNAKE assertions and updated them
- [x] 6.3 Confirmed no test asserts the old envelope's nested `error` key anywhere — full suite (137 tests) passes
- [x] 6.4 (added beyond the original plan) `QueryErrorResponseTests.cs`: end-to-end coverage through the real ASP.NET Core pipeline (malformed JSON, wrong type, unreachable-database case)

## 7. Docs

- [x] 7.1 Rewrote the "Errors and status codes" section of `samples/queries/README.md` to the new shape
- [x] 7.2 Re-verified live against the running app (fresh `dotnet build` + `dotnet <dll>` + real `curl` calls) before finalizing the README update, including the exact `invalid_token` case that motivated this change — confirmed `{"detail":"The access token is invalid or expired.","sql":null,"code":"invalid_token"}`, plus authentication_required, unknown_measure with a live did-you-mean suggestion, malformed JSON, wrong type, model_not_found, and the measures+calculations `query_execution_failed` case with real compiled SQL in `sql`
