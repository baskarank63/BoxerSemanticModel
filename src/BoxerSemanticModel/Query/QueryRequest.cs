using System.Text.Json.Serialization;

namespace BoxerSemanticModel.Query;

/// <summary>
/// The wire contract is `{ "field": "...", "desc": true|false }` — a boolean flag.
/// `desc: false` (the default when omitted) sorts ascending; `desc: true` sorts descending.
/// </summary>
public sealed record OrderByClause(
    [property: JsonPropertyName("field")] string Field,
    [property: JsonPropertyName("desc")] bool Desc = false)
{
    public bool IsDescending => Desc;
}

/// <summary>
/// The V1 semantic QueryRequest body (semantic-query-api spec). Property names carry
/// explicit snake_case `JsonPropertyName` attributes — without them, `order_by` would
/// silently fail to bind under ASP.NET Core's default camelCase policy (case-insensitive
/// matching does not bridge the underscore), leaving it empty regardless of what the
/// caller sent.
/// </summary>
public sealed record QueryRequest
{
    [JsonPropertyName("model")]
    public required string Model { get; init; }

    [JsonPropertyName("dimensions")]
    public List<string> Dimensions { get; init; } = [];

    [JsonPropertyName("measures")]
    public List<string> Measures { get; init; } = [];

    [JsonPropertyName("calculations")]
    public List<string> Calculations { get; init; } = [];

    [JsonPropertyName("filters")]
    public List<FilterNode> Filters { get; init; } = [];

    [JsonPropertyName("order_by")]
    public List<OrderByClause> OrderBy { get; init; } = [];

    [JsonPropertyName("limit")]
    public int? Limit { get; init; }

    [JsonPropertyName("offset")]
    public int? Offset { get; init; }

    /// <summary>
    /// Optional reference date supplied by the caller. Defaults to null. It is carried
    /// through the request (and the cache key) only — it is NOT used to build the SQL.
    /// </summary>
    [JsonPropertyName("anchor_date")]
    public DateTime? AnchorDate { get; init; }
}
