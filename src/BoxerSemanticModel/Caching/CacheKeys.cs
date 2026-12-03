namespace BoxerSemanticModel.Caching;

/// <summary>
/// Model-list and per-model schema cache keys (cache-provider-abstraction spec).
/// Query-result keys are computed separately by <see cref="BoxerSemanticModel.Query.QueryCacheKeyBuilder"/>
/// per design decision 19 — kept apart deliberately so there is one source of truth
/// for each key's formula.
/// </summary>
public static class CacheKeys
{
    private const string ModelsListKey = "models:list";
    private const string CalendarTypesKey = "calendar_types:list";
    private const string SchemaPrefix = "schema:";
    public const string QueryResultPrefix = "query:";

    public static string ModelsList() => ModelsListKey;

    public static string CalendarTypes() => CalendarTypesKey;

    public static string Schema(string modelName) => $"{SchemaPrefix}{modelName}";
}
