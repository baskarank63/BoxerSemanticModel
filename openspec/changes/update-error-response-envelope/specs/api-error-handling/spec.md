## MODIFIED Requirements

### Requirement: Standard error response envelope
The system SHALL return errors from every endpoint using a flat JSON body: `{ "detail": "<human-readable message>", "sql": "<compiled SQL that failed, or null>", "code": "<stable snake_case identifier>" }`. There is no nesting under an `error` key, and no separate `details` array — a suggestion or field reference, when relevant, is folded into `detail` as prose (see "Did-you-mean suggestions on unknown-field errors" below).

#### Scenario: Generic error body
- **WHEN** any endpoint returns an error response
- **THEN** the response body is a flat JSON object with exactly `detail`, `sql`, and `code` at the top level — no `error` wrapper object

#### Scenario: `sql` is null except for post-compilation execution failures
- **WHEN** an error response is returned for any failure that occurs before or without a compiled SQL statement (validation errors, authentication/authorization failures, unknown model, database/cache unavailable before compilation)
- **THEN** the response body's `sql` field is `null`

#### Scenario: `sql` is populated when the engine compiled but execution failed
- **WHEN** a query compiles successfully and then fails during execution against the database (a `query_execution_failed` or `db_timeout` error)
- **THEN** the response body's `sql` field contains the exact compiled SQL statement that was attempted

### Requirement: Error code vocabulary is stable, snake_case, and machine-branchable
The system SHALL identify every error with a stable `code` string in snake_case (not UPPER_SNAKE_CASE), drawn from a fixed vocabulary: `unknown_dimension`, `unknown_measure`, `unknown_calculation`, `unknown_field` (an unknown filter or order-by field), `invalid_filter_operator`, `invalid_filter_group`, `no_join_path`, `bad_request`, `model_not_found`, `authentication_required`, `forbidden`, `invalid_client_credentials`, `database_unavailable`, `cache_unavailable`, `db_timeout`, `query_execution_failed`, `internal_server_error`. Each code SHALL map to exactly one HTTP status category, consistent with the "HTTP status codes reflect the actual failure category" requirement below.

#### Scenario: Code identifies the specific validation failure
- **WHEN** a `POST /api/v1/query` request references an unknown dimension, measure, calculation, or filter/order-by field, or an unsupported filter operator, or a malformed filter group
- **THEN** the response's `code` is the corresponding vocabulary entry (`unknown_dimension`, `unknown_measure`, `unknown_calculation`, `unknown_field`, `invalid_filter_operator`, or `invalid_filter_group`) and the HTTP status is 422

#### Scenario: Codes are consistently cased
- **WHEN** any error response is returned
- **THEN** `code` contains only lowercase letters, digits, and underscores — never uppercase

### Requirement: Every request carries a correlation/request identifier
The system SHALL assign a correlation/request identifier to every request, return it in an `X-Request-Id` response header, and include it in the structured server-side log entries for that request. The `X-Request-Id` header is the sole carrier of this identifier — it is not duplicated into the error response body, which has no room for it under the flat `{detail, sql, code}` shape.

#### Scenario: Successful request returns a request ID header
- **WHEN** a client sends any request that succeeds
- **THEN** the response includes an `X-Request-Id` header

#### Scenario: Error response still carries the request ID via the header, not the body
- **WHEN** a request results in an error response
- **THEN** the response's `X-Request-Id` header is present and can be used to locate the corresponding server-side log entry, and the error body itself contains no request-id field

## ADDED Requirements

### Requirement: Did-you-mean suggestions on unknown-field errors
The system SHALL, when a request references an unknown dimension, measure, calculation, or filter/order-by field, compute the closest matching real name from the resolved model's known fields of the same kind (dimensions+measures for a field/dimension/measure lookup, calculation names for a calculation lookup) and append `Did you mean '<closest match>'?` to `detail` when a sufficiently close match exists. When no candidate is close enough to be useful, `detail` SHALL contain only the base "does not exist in the model" message, with no suggestion clause.

#### Scenario: A close typo produces a suggestion
- **WHEN** a request references an unknown measure that is a close match (e.g. one substitution/insertion/deletion) to exactly one real measure on the resolved model
- **THEN** `detail` ends with `Did you mean '<the real measure name>'?`

#### Scenario: No close match produces no suggestion
- **WHEN** a request references an unknown field with no reasonably close real name on the resolved model
- **THEN** `detail` contains the base error message only, with no `Did you mean` clause

#### Scenario: Suggestions only draw from the relevant candidate list
- **WHEN** a request references an unknown dimension
- **THEN** any suggested name comes from the model's dimension or measure names — never from its calculation names, and vice versa for an unknown calculation
