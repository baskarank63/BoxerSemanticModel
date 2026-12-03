using System.Text.Json;
using BoxerSemanticModel.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BoxerSemanticModel.Caching;

public enum CacheDataSource
{
    Cache,
    Database,
}

public sealed record CacheReadResult<T>(bool Hit, T? Value, CacheDataSource Source);

/// <summary>Raised when the cache backend is unavailable and the configured policy is FailClosed.</summary>
public sealed class CacheUnavailableException(string backend) : Exception($"Cache backend '{backend}' is unavailable and FailurePolicy is FailClosed.");

/// <summary>
/// Applies TTL and the configured fail-open/fail-closed policy (design decisions 17 & 21)
/// on top of a raw <see cref="ICacheBackend"/>. Application services should depend on this,
/// not on ICacheBackend directly.
/// </summary>
public interface ICacheService
{
    Task<T?> TryGetAsync<T>(string key, CancellationToken cancellationToken = default);

    Task SetAsync<T>(string key, T value, CancellationToken cancellationToken = default);

    Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default);

    /// <summary>Clears every cached entry (models, schemas, query results) — used by the cache-removal endpoint.</summary>
    Task ClearAllAsync(CancellationToken cancellationToken = default);
}

public sealed class CacheService(ICacheBackend backend, IOptions<CacheOptions> options, ILogger<CacheService> logger) : ICacheService
{
    private readonly CacheOptions _options = options.Value;

    public async Task<T?> TryGetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            var raw = await backend.GetAsync(key, cancellationToken);
            return raw is null ? default : JsonSerializer.Deserialize<T>(raw);
        }
        catch (CacheBackendUnavailableException ex)
        {
            return HandleFailure<T>(ex);
        }
    }

    public async Task SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
    {
        try
        {
            var raw = JsonSerializer.Serialize(value);
            await backend.SetAsync(key, raw, TimeSpan.FromSeconds(_options.TimeToLiveSeconds), cancellationToken);
        }
        catch (CacheBackendUnavailableException ex)
        {
            HandleFailure<object>(ex);
        }
    }

    public async Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        try
        {
            await backend.RemoveByPrefixAsync(prefix, cancellationToken);
        }
        catch (CacheBackendUnavailableException ex)
        {
            HandleFailure<object>(ex);
        }
    }

    public async Task ClearAllAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await backend.RemoveByPrefixAsync(string.Empty, cancellationToken);
        }
        catch (CacheBackendUnavailableException ex)
        {
            HandleFailure<object>(ex);
        }
    }

    private T? HandleFailure<T>(CacheBackendUnavailableException ex)
    {
        if (_options.FailurePolicy == CacheFailurePolicy.FailClosed)
        {
            throw new CacheUnavailableException(ex.Backend);
        }

        // FailOpen: log and treat as a cache miss so the caller proceeds to live execution.
        logger.LogWarning(ex, "Cache backend {Backend} unavailable; failing open (miss).", ex.Backend);
        return default;
    }
}
