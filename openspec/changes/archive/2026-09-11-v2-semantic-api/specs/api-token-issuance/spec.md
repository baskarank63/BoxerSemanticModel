## ADDED Requirements

### Requirement: Client-credentials token issuance endpoint
The system SHALL expose an endpoint that accepts client credentials (a client ID and client secret) and issues a self-signed bearer access token for machine-to-machine/programmatic access, as an alternative to the OAuth2 Authorization Code Bearer flow used by interactive (browser/SPA) clients.

#### Scenario: Valid credentials issue a token
- **WHEN** a client calls the token endpoint with a valid client ID and client secret
- **THEN** the system returns a bearer access token, its token type, and its expiry

#### Scenario: Invalid credentials are rejected
- **WHEN** a client calls the token endpoint with an unknown client ID or an incorrect client secret
- **THEN** the system returns a 401 response and does not issue a token

### Requirement: Issued tokens default to a 1-hour expiry, configurable
The system SHALL set issued tokens to expire 1 hour after issuance by default, and SHALL allow this expiry duration to be overridden via application configuration without a code change.

#### Scenario: Default expiry
- **WHEN** the token expiry is not explicitly configured
- **THEN** a newly issued token expires 1 hour (3600 seconds) after issuance, and the response's expiry value reflects that

#### Scenario: Configured expiry overrides the default
- **WHEN** the token expiry is set to a non-default value via application configuration
- **THEN** newly issued tokens expire after that configured duration instead of the 1-hour default, and the response's expiry value reflects it

### Requirement: Self-issued tokens are honored by the protected endpoints
The system SHALL accept a valid self-issued bearer token as authentication for `/api/v1/models`, `/api/v1/models/{name}/schema`, `/api/v1/query`, and the cache-removal endpoint, in addition to a valid Keycloak-issued OAuth2 Authorization Code Bearer token.

#### Scenario: Self-issued token grants access to a protected endpoint
- **WHEN** a client presents a valid, unexpired self-issued token as `Authorization: Bearer <token>` to a protected endpoint
- **THEN** the request is authenticated and proceeds, the same as it would with a valid Keycloak-issued token

#### Scenario: Expired self-issued token is rejected
- **WHEN** a client presents a self-issued token past its expiry to a protected endpoint
- **THEN** the system returns a 401 response

### Requirement: Client secret is never exposed in responses or logs
The system SHALL NOT include the client secret in the token endpoint's response body (beyond what the caller already sent), in error responses, or in any server-side log entry.

#### Scenario: Client secret is absent from logs
- **WHEN** a token issuance request (successful or failed) is logged
- **THEN** the log entry does not contain the client secret
