## ADDED Requirements

### Requirement: Models listing endpoint
The system SHALL expose `GET /api/v1/models` that returns the list of semantic models discovered across the configured database servers, using the response format:
```
{
  "models": [
    { "name": "string", "description": "string" }
  ]
}
```

#### Scenario: Multiple models configured
- **WHEN** a client sends `GET /api/v1/models` and two or more models are discoverable
- **THEN** the response contains a `models` array with one entry per model, each including `name` and `description`

#### Scenario: No models configured
- **WHEN** a client sends `GET /api/v1/models` and no database servers are configured
- **THEN** the response contains `models: []`

### Requirement: Models are discovered dynamically, not read from a static registry
The system SHALL discover models by connecting to each configured database server and listing the databases present on it (Cube.js-style discovery), rather than reading a fixed per-model list from configuration.

#### Scenario: A newly created database on a configured server appears without a config change
- **WHEN** a new database is created on an already-configured server and `GET /api/v1/models` is called
- **THEN** the new database appears in the `models` array without any change to `appsettings.json`

### Requirement: Models endpoint supports multiple configured database providers
The system SHALL correctly list models regardless of which supported database provider (PostgreSQL, MySQL, SQL Server, or StarRocks) each configured server uses.

#### Scenario: Models span multiple providers
- **WHEN** the configuration defines one server backed by PostgreSQL and another backed by SQL Server
- **THEN** `GET /api/v1/models` returns models discovered from both servers in the `models` array with their `name` and `description`
