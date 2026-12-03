namespace BoxerSemanticModel.Caching;

/// <summary>
/// Common cache-backend contract (design decision 21). Implemented by both the
/// in-memory and Redis backends so callers never depend on a specific technology.
/// </summary>
public interface ICacheBackend
{
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    Task SetAsync(string key, string value, TimeSpan ttl, CancellationToken cancellationToken = default);

    Task RemoveAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Removes every entry under a key prefix (used by the cache-removal endpoint).</summary>
    Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default);
}

/// <summary>Thrown by <see cref="ICacheBackend"/> implementations on a backend-level failure (e.g., Redis unreachable).</summary>
public sealed class CacheBackendUnavailableException(string backend, Exception inner)
    : Exception($"Cache backend '{backend}' is unavailable.", inner)
{
    public string Backend { get; } = backend;
}
