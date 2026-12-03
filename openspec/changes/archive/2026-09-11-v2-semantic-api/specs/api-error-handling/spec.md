## ADDED Requirements

### Requirement: Standard error response envelope
The system SHALL return errors from every endpoint using a consistent JSON envelope: `{ "error": { "code": "<machine-readable code>", "message": "<human-readable message>", "details": [...] } }`, where `details` is an optional array of field-level information for validation failures.

#### Scenario: Generic error envelope
- **WHEN** any endpoint returns an error response
- **THEN** the response body is a JSON object with a top-level `error` object containing at least `code` and `message`

#### Scenario: Field-level validation details
- **WHEN** a request fails validation on one or more specific fields
- **THEN** the error response's `error.details` array contains an entry per invalid field, each identifying the field and a description of the problem

### Requirement: HTTP status codes reflect the actual failure category
The system SHALL select the HTTP status code for each error based on the category of failure, rather than defaulting to 500 for all errors: 400 for malformed requests, 401 for missing/invalid/expired authentication, 403 for authenticated-but-unauthorized requests, 404 for an unknown model/resource, 422 for structurally valid but semantically invalid requests, 429 for rate-limit violations where rate limiting is enabled, 500 for unexpected application errors or post-compilation query execution failures, 503 for unreachable database or cache dependencies, and 504 for query timeouts.

#### Scenario: Malformed request body
- **WHEN** a client sends a request with invalid JSON or an invalid `limit`, `offset`, or `anchor_date` format
- **THEN** the system returns a 400 response

#### Scenario: Semantically invalid but well-formed query request
- **WHEN** a client sends a `POST /api/v1/query` request that is valid JSON but references an unknown dimension, measure, or filter field, or an unsupported filter operator, or a malformed filter group
- **THEN** the system returns a 422 response with an error code identifying the specific validation failure (e.g., invalid dimension, invalid measure, invalid filter, invalid filter operator, invalid filter group)

#### Scenario: Database dependency unreachable
- **WHEN** the resolved model's configured database cannot be reached
- **THEN** the system returns a 503 response

#### Scenario: Query exceeds configured timeout
- **WHEN** a query's execution exceeds the configured execution timeout
- **THEN** the system returns a 504 response rather than an open-ended hang or a generic 500

### Requirement: Error responses never expose sensitive or internal details
The system SHALL NOT include database connection strings, credentials, access tokens, stack traces, raw provider exception text, source file paths, or internal class/type names in any error response body.

#### Scenario: Database connection failure does not leak the connection string
- **WHEN** a database connection failure produces a 503 error response
- **THEN** the response body contains no connection string, credentials, or raw driver exception text

#### Scenario: Unexpected application error does not leak internals
- **WHEN** an unhandled exception produces a 500 error response
- **THEN** the response body contains a generic error code/message only, with no stack trace, file path, or internal type name

### Requirement: Detailed errors are logged server-side, not returned to the client
The system SHALL log the full exception detail (exception type, message, stack trace, endpoint, HTTP method, database provider where applicable, and execution timing) internally for every unexpected or infrastructure-level error, while excluding access tokens, passwords, connection strings containing credentials, and other secrets from those logs.

#### Scenario: Internal log captures diagnostic detail omitted from the response
- **WHEN** an unexpected error occurs while handling a request
- **THEN** the server-side log entry includes the exception type, message, and stack trace, while the client-facing error response omits all of that detail

### Requirement: Logs write to rotating files only, split into a debugging stream and an error stream
The system SHALL write all logs to file — no console sink — split into two independently-rotating streams: a debugging stream (every level below Error) and an error stream (Error and Fatal only). Each stream SHALL roll over to a new file once the current file reaches the configured size limit, and SHALL retain at most the configured number of files, deleting the oldest file in that stream once a new one would exceed that count.

#### Scenario: Nothing is written to the console
- **WHEN** the application logs any entry, at any level
- **THEN** the entry is written to a log file, and no log output appears on the console

#### Scenario: Debug and error entries land in separate files
- **WHEN** the application logs an Information-level entry and, separately, an Error-level entry
- **THEN** the Information entry appears only in the debugging stream's current file, and the Error entry appears only in the error stream's current file

#### Scenario: A file rolls over at the size limit
- **WHEN** a stream's current file reaches the configured size limit (10 MB by default)
- **THEN** subsequent entries for that stream are written to a new file, not appended past the limit

#### Scenario: The oldest file is deleted once the retention count would be exceeded
- **WHEN** a stream already has the configured maximum number of retained files (3 by default) and a new file is created for that same stream
- **THEN** the oldest file in that stream is deleted, so the stream never holds more than the configured count at once

### Requirement: Every request logs a start entry
The system SHALL log a structured entry when it begins handling any request, including at minimum: request ID, endpoint/route, HTTP method, timestamp, and the resolved model name where applicable.

#### Scenario: Start log entry is written before processing begins
- **WHEN** the system begins handling any request
- **THEN** it writes a structured log entry containing the request ID, endpoint, HTTP method, timestamp, and model name (if the route includes one), before the request's business logic executes

### Requirement: Every request logs a completion entry with outcome and data-source details
The system SHALL log a structured entry when it finishes handling any request, including at minimum: request ID, endpoint, HTTP status code, and duration in milliseconds. For a request whose data can come from cache or from live execution (`/api/v1/models`, `/api/v1/models/{name}/schema`, `/api/v1/query`), the completion log entry SHALL additionally record the data source (`cache` or `database`/`server`) and, when a cache lookup occurred, the cache key used — as a non-reversible identity/fingerprint, never the raw connection string or any credential.

#### Scenario: Completion log entry records success and timing
- **WHEN** the system finishes handling any request successfully
- **THEN** it writes a structured log entry containing the request ID, endpoint, HTTP status code, and duration in milliseconds

#### Scenario: Completion log entry identifies whether the response came from cache or live execution
- **WHEN** a `/api/v1/query` (or `/api/v1/models`, `/api/v1/models/{name}/schema`) request completes
- **THEN** the completion log entry records whether the data was served from cache or from a live database/server execution, and includes the cache key used when a cache lookup occurred

#### Scenario: Logged cache key excludes credentials
- **WHEN** a completion log entry includes a cache key
- **THEN** the logged cache key contains only a non-reversible identity/fingerprint of the underlying connection, never the literal connection string or any embedded credential

#### Scenario: Secrets are excluded from logs
- **WHEN** an error occurs during a request that carried a bearer token or a database connection with credentials
- **THEN** the internal log entry does not contain the raw access token or the credential-bearing portion of the connection string

### Requirement: Every request carries a correlation/request identifier
The system SHALL assign a correlation/request identifier to every request, return it in an `X-Request-Id` response header, include it in the structured server-side log entries for that request, and include it as `error.request_id` in error responses.

#### Scenario: Successful request returns a request ID header
- **WHEN** a client sends any request that succeeds
- **THEN** the response includes an `X-Request-Id` header

#### Scenario: Error response includes the request ID for support correlation
- **WHEN** a request results in an error response
- **THEN** the error body's `error.request_id` matches the `X-Request-Id` response header and can be used to locate the corresponding server-side log entry

### Requirement: Cache failures follow a configured failure policy
The system SHALL handle a cache-provider failure (e.g., Redis unavailable) according to a configured policy: `FailOpen`, where the request proceeds by executing directly against the database with the cache failure logged but not surfaced to the client, or `FailClosed`, where the system returns a 503 `CACHE_UNAVAILABLE` error instead of executing the request.

#### Scenario: Fail-open policy bypasses an unavailable cache
- **WHEN** the cache provider is unreachable and the configured failure policy is `FailOpen`
- **THEN** the request is served by executing directly against the database, and the response does not indicate a cache-related error

#### Scenario: Fail-closed policy rejects the request when the cache is unavailable
- **WHEN** the cache provider is unreachable and the configured failure policy is `FailClosed`
- **THEN** the system returns a 503 response with a `CACHE_UNAVAILABLE` error code and does not attempt to execute the request against the database
