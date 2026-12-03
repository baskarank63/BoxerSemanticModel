using System.Text.Json.Serialization;
using BoxerSemanticModel.Query;

namespace BoxerSemanticModel.Models;

public sealed record ModelListResponse([property: JsonPropertyName("models")] IReadOnlyList<ModelInfo> Models);

/// <summary>A groupable, non-numeric field — e.g. `table.column` of type string/date.</summary>
public sealed record CatalogDimensionDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("nullable")] bool Nullable,
    [property: JsonPropertyName("source_model")] string? SourceModel);

/// <summary>An aggregatable numeric field — e.g. `table.column` of type integer/decimal(p,s).</summary>
public sealed record CatalogMeasureDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("nullable")] bool Nullable,
    [property: JsonPropertyName("source_model")] string? SourceModel);

/// <summary>
/// A derived aggregation over a measure — auto-generated from that measure's suggested
/// aggregations (design decision 20: string→COUNT, integer→SUM+COUNT, decimal→SUM), not
/// a hand-authored cross-field formula. `formula`/`inputs` describe a single aggregation
/// function applied to one measure (e.g. `SUM(sales.revenue)`), not an arbitrary
/// expression combining several fields.
/// </summary>
public sealed record CatalogCalculationDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("formula")] string Formula,
    [property: JsonPropertyName("inputs")] IReadOnlyList<string> Inputs,
    [property: JsonPropertyName("format")] string Format,
    [property: JsonPropertyName("decimals")] int Decimals,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("source_model")] string? SourceModel);

public sealed record SchemaResponseDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("dimensions")] IReadOnlyList<CatalogDimensionDto> Dimensions,
    [property: JsonPropertyName("measures")] IReadOnlyList<CatalogMeasureDto> Measures,
    [property: JsonPropertyName("calculations")] IReadOnlyList<CatalogCalculationDto> Calculations,
    [property: JsonPropertyName("required_filters")] IReadOnlyList<string> RequiredFilters);

public sealed record QueryWarningDto(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);

/// <summary>
/// Execution/cache/pagination metadata, nested under `meta` on <see cref="QueryResponseDto"/>
/// per the V1 QueryResponse contract. `federated`/`federation_source_models` are always
/// `false`/`[]` for now — no cross-model federation source exists yet (see SchemaService's
/// note on `source_model`); left honest rather than guessed.
/// </summary>
public sealed record QueryResponseMetaDto(
    [property: JsonPropertyName("timestamp")] string Timestamp,
    [property: JsonPropertyName("model_was_cached")] bool ModelWasCached,
    [property: JsonPropertyName("result_cache_hit")] bool ResultCacheHit,
    [property: JsonPropertyName("result_cache_key")] string? ResultCacheKey,
    [property: JsonPropertyName("active_refs")] IReadOnlyList<string> ActiveRefs,
    [property: JsonPropertyName("federated")] bool Federated,
    [property: JsonPropertyName("federation_source_models")] IReadOnlyList<string> FederationSourceModels,
    [property: JsonPropertyName("warnings")] IReadOnlyList<QueryWarningDto> Warnings,
    [property: JsonPropertyName("limit")] int? Limit,
    [property: JsonPropertyName("offset")] int? Offset,
    [property: JsonPropertyName("has_more")] bool HasMore);

public sealed record QueryResponseDto(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("columns")] IReadOnlyList<string> Columns,
    [property: JsonPropertyName("rows")] IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    [property: JsonPropertyName("row_count")] int RowCount,
    [property: JsonPropertyName("timings")] QueryTimings Timings,
    [property: JsonPropertyName("meta")] QueryResponseMetaDto Meta,
    [property: JsonPropertyName("sql")] string? Sql);

/// <summary>
/// Flat error body (api-error-handling spec): `detail` is human-readable and safe to show
/// directly in dev tools; `sql` is `null` except when the engine compiled the query but
/// failed during execution (`query_execution_failed`/`db_timeout`), in which case it's the
/// exact compiled SQL that was attempted; `code` is a stable snake_case identifier. The
/// correlation/request ID is carried only by the `X-Request-Id` response header now, not
/// duplicated into this body.
/// </summary>
public sealed record ErrorResponseDto(
    [property: JsonPropertyName("detail")] string Detail,
    [property: JsonPropertyName("sql")] string? Sql,
    [property: JsonPropertyName("code")] string Code);

public sealed record TokenResponseDto(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);

public sealed record CalendarTypeItemDto(
    [property: JsonPropertyName("calendar_type_id")] int CalendarTypeId,
    [property: JsonPropertyName("calendar_name")] string CalendarName);

public sealed record CalendarTypesResponseDto(
    [property: JsonPropertyName("calendar_types")] IReadOnlyList<CalendarTypeItemDto> CalendarTypes,
    [property: JsonPropertyName("count")] int Count);
