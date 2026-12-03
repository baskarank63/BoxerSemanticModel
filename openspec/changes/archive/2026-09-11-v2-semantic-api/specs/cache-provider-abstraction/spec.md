## ADDED Requirements

### Requirement: Memory and Redis cache backends are both supported
The system SHALL support caching via an in-memory backend and via Redis, selectable without code changes.

#### Scenario: Memory backend serves cache operations
- **WHEN** the cache backend is configured as in-memory
- **THEN** model-list, schema, and query-result cache reads/writes are served by the in-memory backend

#### Scenario: Redis backend serves cache operations
- **WHEN** the cache backend is configured as Redis with a connection string
- **THEN** model-list, schema, and query-result cache reads/writes are served by Redis using the configured connection

### Requirement: Cache backend and connection details are configuration-driven
The system SHALL read the active cache backend (Memory or Redis) and, when Redis is selected, its connection details from application configuration, and SHALL NOT hard-code the backend or connection details in source.

#### Scenario: Switching backend via configuration
- **WHEN** the configured cache backend value is changed from Memory to Redis (with a valid Redis connection string supplied)
- **THEN** the application uses Redis for subsequent cache operations without a code change

#### Scenario: Redis connection details are not hard-coded
- **WHEN** the Redis backend is active
- **THEN** its connection string/host/credentials are read from configuration, not embedded in source code

### Requirement: Cache time-to-live is configurable
The system SHALL allow the cache time-to-live (expiration) to be set via configuration, independently of which backend (Memory or Redis) is active, and SHALL apply it to cached model lists, schemas, and query results.

#### Scenario: Entry expires after the configured TTL
- **WHEN** a cache entry's configured TTL elapses
- **THEN** a subsequent request for that same entry is treated as a cache miss and re-populates the cache

#### Scenario: TTL is configurable without a code change
- **WHEN** the configured TTL value is changed
- **THEN** newly written cache entries honor the new TTL, without requiring a code change

### Requirement: Model-list and schema cache keys are scoped by model
The system SHALL key the model-list cache with a fixed, backend-wide key, and SHALL key each model's schema cache by that model's name (and, where a model's connection can change independently of its name, by connection identity as well), so that one model's cached schema is never returned for another.

#### Scenario: Two models' schemas do not collide
- **WHEN** schemas for two different models are cached
- **THEN** each is retrievable only under its own model-scoped cache key

Query-result cache key composition (type, connection identity, and query payload) is defined by `semantic-query-api`'s "Cache key is derived from connection identity and the full query payload" requirement — not restated here to avoid two competing definitions of the same key.
