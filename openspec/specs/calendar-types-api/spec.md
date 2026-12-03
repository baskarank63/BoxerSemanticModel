## Requirements

### Requirement: Calendar types listing endpoint
The system SHALL expose `GET /api/v1/calendar_types` that returns the list of supported calendar types, including identifier, name, and total count, using the response format:
```json
{
  "calendar_types": [
    { "calendar_type_id": 1, "calendar_name": "Boxer Fiscal" },
    { "calendar_type_id": 2, "calendar_name": "Gregorian" }
  ],
  "count": 2
}
```

#### Scenario: Calendar types listing returns standard types
- **WHEN** a client sends an authenticated `GET /api/v1/calendar_types`
- **THEN** the system returns HTTP 200 OK with a JSON payload containing the `calendar_types` array with items having integer `calendar_type_id` and string `calendar_name`, and integer `count` equal to the number of types.

### Requirement: Protected calendar types endpoint requires authentication
The system SHALL require a valid OAuth 2.0 access token via `Authorization: Bearer <token>` before granting access to `GET /api/v1/calendar_types`.

#### Scenario: Request without token is rejected
- **WHEN** a client sends `GET /api/v1/calendar_types` without an `Authorization` header
- **THEN** the system returns HTTP 401 Unauthorized with error code `authentication_required`.

#### Scenario: Request with valid bearer token succeeds
- **WHEN** a client sends `GET /api/v1/calendar_types` with a valid bearer token
- **THEN** the system returns HTTP 200 OK and executes the endpoint.

### Requirement: Calendar types caching
The system SHALL cache the calendar types response using the configured cache provider (`Cache:Backend`) under cache key `calendar_types:list`.

#### Scenario: Subsequent requests served from cache
- **WHEN** `GET /api/v1/calendar_types` is called multiple times
- **THEN** subsequent calls retrieve data from cache until the cache expires or is cleared.
