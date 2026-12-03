## ADDED Requirements

### Requirement: Model schema endpoint
The system SHALL expose `GET /api/v1/models/{name}/schema` that returns the dimension/measure/calculation catalog for the model identified by the `name` route parameter, resolved from the corresponding configured database connection:
```
{
  "name": "string",
  "dimensions": [ { "name": "string", "type": "string", "nullable": bool, "source_model": "string|null" } ],
  "measures":   [ { "name": "string", "type": "string", "nullable": bool, "source_model": "string|null" } ],
  "calculations": [ { "name", "label", "description", "formula", "inputs": ["string"], "format", "decimals", "type", "nullable": bool, "source_model" } ]
}
```
`required_filters` is not part of the response — dropped per explicit product decision (it was always an empty array with no configuration source producing it; live testing against the real contract confirmed it's not expected).
Decimal type strings render with a space after the comma — `decimal(38, 6)`, not `decimal(38,6)`.

#### Scenario: Valid model with multiple columns
- **WHEN** a client sends `GET /api/v1/models/{name}/schema` for a model with columns spanning both classifications
- **THEN** the response includes every string/date/boolean column as a `dimensions` entry and every integer/decimal column as a `measures` entry, each named `table.column`

### Requirement: Schema retrieval connects using the model's configured provider
The system SHALL connect to the database using the database provider and connection details of the configured server hosting the requested model.

#### Scenario: Schema retrieved from a SQL Server-backed model
- **WHEN** a client requests the schema for a model discovered on a server configured with the SQL Server provider
- **THEN** the system connects using the SQL Server provider implementation and returns dimensions/measures/calculations derived from SQL Server's metadata

### Requirement: Schema endpoint works consistently across all supported providers
The system SHALL return schema information in the same response structure regardless of which supported database provider (PostgreSQL, MySQL, or SQL Server) backs the requested model.

#### Scenario: Same response shape across providers
- **WHEN** the schema endpoint is called for two models backed by different supported providers
- **THEN** both responses conform to the same `name`/`dimensions`/`measures`/`calculations` structure, differing only in content

### Requirement: Unknown model name is handled as not found
The system SHALL return a 404 response when the requested model name does not match any discovered model.

#### Scenario: Requesting schema for a non-existent model
- **WHEN** a client sends `GET /api/v1/models/{name}/schema` with a `name` that is not discoverable on any configured server
- **THEN** the system returns a 404 response and does not attempt a further database connection

### Requirement: Column metadata produces a suggested default aggregation calculation based on data type
The system SHALL include, for each measure column, one calculation per suggested aggregation derived from that column's data type: a string/text column SHALL suggest `COUNT`; an integer column SHALL suggest both `SUM` and `COUNT` (in that order); a decimal/floating-point numeric column SHALL suggest `SUM`. This is advisory metadata for callers building queries — it does not restrict which aggregation a query may actually request via `calculations`.

#### Scenario: String column suggests COUNT
- **WHEN** the schema response includes a string/text measure column
- **THEN** a `count`-suffixed calculation with formula `COUNT(field)` is present for that column

#### Scenario: Integer column suggests both SUM and COUNT
- **WHEN** the schema response includes an integer column
- **THEN** both a `_sum` and a `_count` calculation are present for that column

#### Scenario: Decimal/numeric column suggests SUM
- **WHEN** the schema response includes a decimal or floating-point numeric column
- **THEN** only a `_sum` calculation is present for that column

### Requirement: A table with two or more measures produces a count-ratio calculation
The system SHALL, for each table with two or more measure columns, include one additional calculation pairing that table's first two measure columns (in declared order) as `COUNT(first) / COUNT(second)`.

#### Scenario: Table with two or more measures
- **WHEN** the schema response includes a table with two or more measure columns
- **THEN** exactly one calculation with two `inputs` (the first two measure columns in declared order) and formula `COUNT(first) / COUNT(second)` is present for that table

#### Scenario: Table with fewer than two measures
- **WHEN** a table has zero or one measure columns
- **THEN** no count-ratio calculation is produced for that table

### Requirement: Each calculation carries its own result type and nullability
The system SHALL include, for every calculation, a `type` describing the calculation's own result type and a `nullable` flag describing whether that calculation can produce a null result — derived from the aggregation/formula actually used, never hard-coded to a single value across all calculations.

#### Scenario: A COUNT-based calculation is integer-typed and never null
- **WHEN** the schema response includes a `COUNT`-based calculation
- **THEN** its `type` is `"integer"` and its `nullable` is `false` (a count is 0, never null)

#### Scenario: A SUM-based calculation keeps its source column's type and can be null
- **WHEN** the schema response includes a `SUM`-based calculation
- **THEN** its `type` matches the source measure column's own `type`, and its `nullable` is `true`

#### Scenario: The count-ratio calculation is decimal-typed and can be null
- **WHEN** the schema response includes the count-ratio calculation (previous requirement)
- **THEN** its `type` is `"decimal(38, 6)"` and its `nullable` is `true` (the divide-by-zero guard can produce a null result)

### Requirement: Database connection failure is handled without leaking internals
The system SHALL return a controlled error response when it cannot connect to the resolved model's database, without exposing credentials or connection string details.

#### Scenario: Configured database is unreachable
- **WHEN** a client requests the schema for a model whose database is unreachable
- **THEN** the system returns an appropriate error response indicating a dependency failure, and the response body does not contain the connection string, credentials, or raw provider exception internals
