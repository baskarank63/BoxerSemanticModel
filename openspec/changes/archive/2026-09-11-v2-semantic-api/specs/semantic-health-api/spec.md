## ADDED Requirements

### Requirement: Health endpoint
The system SHALL expose `GET /api/v1/health` that returns a successful response when the REST API application/server is running and able to respond to requests, in the shape `{ "status": "ok", "detail": "<component>=<up|down>[; <component>=<up|down>...]" }`.

#### Scenario: Server is running and its cache dependency is reachable
- **WHEN** a client sends `GET /api/v1/health` while the application is running and the configured cache backend is reachable
- **THEN** the system returns a successful (2xx) response with `status: "ok"` and `detail` reporting that cache dependency as `up`

### Requirement: Health check does not execute a semantic query
The system SHALL NOT execute any semantic query, model resolution, or query-compilation logic as part of handling `GET /api/v1/health`.

#### Scenario: Health check runs without touching the query pipeline
- **WHEN** a client sends `GET /api/v1/health`
- **THEN** the system responds without invoking the Model Service's query/schema resolution pipeline, the Schema Service, or the query compiler

### Requirement: Health check is database-provider independent
The system SHALL evaluate health independently of the configured database provider(s) — it never opens a model database connection.

#### Scenario: Health succeeds even if a configured database is unreachable
- **WHEN** one or more configured model databases are unreachable
- **THEN** `GET /api/v1/health` still returns a successful response, since it never checks model database connectivity

### Requirement: Health check reports genuine cache-backend status, never fabricated
The system SHALL report the actual reachability of the configured cache backend in `detail`, derived from a real probe of that backend — never a hard-coded or assumed value. The system SHALL NOT report status for a dependency that does not exist in this deployment (e.g., a separate metrics store) rather than fabricate one.

#### Scenario: Cache backend is unreachable
- **WHEN** the configured cache backend cannot be reached
- **THEN** `GET /api/v1/health` still returns `status: "ok"` (health itself is not database/cache-dependent), and `detail` reports that cache dependency as `down`

#### Scenario: Cache backend is Redis
- **WHEN** the configured cache backend is Redis and it is reachable
- **THEN** `detail` includes `cache_redis=up`

#### Scenario: Cache backend is in-memory
- **WHEN** the configured cache backend is the in-memory backend
- **THEN** `detail` includes `cache_memory=up` (always reachable — no external dependency)
