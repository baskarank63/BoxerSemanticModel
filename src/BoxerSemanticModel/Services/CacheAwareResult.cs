namespace BoxerSemanticModel.Services;

/// <summary>
/// Wraps a service result with whether it was served from cache, so controllers can
/// surface `data_source`/cache key to the request-completion log
/// (api-error-handling: "Every V2 request logs a completion entry with outcome and data-source details").
/// </summary>
public sealed record CacheAwareResult<T>(T Value, bool FromCache, string? CacheKey);
