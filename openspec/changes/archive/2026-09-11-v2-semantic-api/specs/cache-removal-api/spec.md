## ADDED Requirements

### Requirement: Authenticated cache removal endpoint
The system SHALL expose an endpoint that removes (clears) cached entries and SHALL require OAuth 2.0 bearer authentication to invoke it, consistent with the other protected operations.

#### Scenario: Authenticated caller clears the cache
- **WHEN** a client with a valid bearer token invokes the cache removal endpoint
- **THEN** the system clears the targeted cache entries and returns a successful response

#### Scenario: Unauthenticated request is rejected
- **WHEN** a client invokes the cache removal endpoint without a valid bearer token
- **THEN** the system returns a 401 response and does not clear any cache entries

### Requirement: Cache removal response mirrors the health response shape
The system SHALL return the cache removal endpoint's successful response as a generic JSON object (the same permissive shape used by `GET /api/v1/health` — an object with no fixed required fields), rather than a strictly-typed schema.

#### Scenario: Response shape matches health's generic object contract
- **WHEN** the cache removal endpoint completes successfully
- **THEN** the response body is a JSON object of the same generic, open-ended shape as the `GET /api/v1/health` response, not a fixed schema like `ModelListResponse` or `QueryResponse`
