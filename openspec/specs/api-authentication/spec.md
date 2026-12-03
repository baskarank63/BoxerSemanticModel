## Requirements

### Requirement: Protected endpoints require OAuth 2.0 bearer authentication
The system SHALL require a valid OAuth 2.0 access token, presented via the `Authorization: Bearer <access_token>` header, before allowing access to `GET /api/v1/models`, `GET /api/v1/models/{name}/schema`, `GET /api/v1/calendar_types`, `POST /api/v1/cache/clear`, and `POST /api/v1/query`.

#### Scenario: Request without a token is rejected
- **WHEN** a client sends a request to a protected endpoint without an `Authorization` header
- **THEN** the system returns a 401 response and does not execute the endpoint's underlying logic

#### Scenario: Request with a valid token is accepted
- **WHEN** a client sends a request to a protected endpoint with a valid, unexpired bearer token
- **THEN** the system validates the token and proceeds to handle the request

### Requirement: Health endpoint is public
The system SHALL NOT require authentication for `GET /api/v1/health`.

#### Scenario: Health check succeeds without a token
- **WHEN** a client sends `GET /api/v1/health` without an `Authorization` header
- **THEN** the system returns a successful health response

### Requirement: Bearer token is accepted only via the Authorization header
The system SHALL accept the access token only through the `Authorization: Bearer <access_token>` HTTP header and SHALL NOT accept it via a query-string parameter or any other request location.

#### Scenario: Token supplied as a query parameter is not honored
- **WHEN** a client sends a request to a protected endpoint with the access token only in a query-string parameter (e.g., `?access_token=...`) and no `Authorization` header
- **THEN** the system treats the request as unauthenticated and returns a 401 response

### Requirement: Invalid or expired tokens are rejected
The system SHALL return a 401 response when the presented bearer token is malformed, has an invalid signature, or has expired.

#### Scenario: Expired token
- **WHEN** a client sends a request to a protected endpoint with an expired bearer token
- **THEN** the system returns a 401 response indicating the token is invalid or expired, without exposing internal token-validation error details

### Requirement: Authenticated but unauthorized requests return 403
The system SHALL return a 403 response when a request carries a valid, authenticated token but the caller lacks permission to access the requested resource.

#### Scenario: Valid token without required permission
- **WHEN** a client sends a request to a protected endpoint with a valid token that does not grant permission for the requested operation
- **THEN** the system returns a 403 response rather than a 401 response

### Requirement: Authentication validation is centralized
The system SHALL validate bearer tokens using a single, centralized authentication mechanism reused by all protected endpoints, rather than duplicating token-validation logic per endpoint.

#### Scenario: Consistent validation across protected endpoints
- **WHEN** the same invalid token is sent to `GET /api/v1/models`, `GET /api/v1/models/{name}/schema`, and `POST /api/v1/query`
- **THEN** all three endpoints reject the request the same way (401, same error contract), reflecting a shared validation mechanism

### Requirement: OpenAPI specification declares the OAuth2 Authorization Code Bearer scheme
The system SHALL declare an OAuth2 security scheme using the Authorization Code flow in its OpenAPI specification, and SHALL apply this security requirement to every protected operation while excluding `/api/v1/health`.

#### Scenario: Protected operations are marked as requiring OAuth2 in the OpenAPI document
- **WHEN** the OpenAPI document is generated
- **THEN** `GET /api/v1/models`, `GET /api/v1/models/{name}/schema`, and `POST /api/v1/query` each declare the OAuth2 Authorization Code Bearer security requirement, and `GET /api/v1/health` declares no security requirement

### Requirement: Swagger UI supports the Authorization Code flow interactively
The system SHALL configure its Swagger UI with the OAuth2 client settings needed to complete an Authorization Code exchange, so a user can authenticate through the "Authorize" action and have the resulting bearer token applied to subsequent "Try it out" requests against protected operations.

#### Scenario: Authorizing through Swagger UI enables calling a protected operation
- **WHEN** a user completes the OAuth2 Authorization Code flow via the Swagger UI "Authorize" action
- **THEN** subsequent "Try it out" requests to protected operations from within Swagger UI include the obtained bearer token in the `Authorization` header
