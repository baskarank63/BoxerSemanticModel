using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;

namespace BoxerSemanticModel.Caching;

/// <summary>In-memory cache backend. Tracks its own keys so prefix removal (cache-clear) is possible.</summary>
public sealed class MemoryCacheBackend(IMemoryCache memoryCache) : ICacheBackend
{
    // IMemoryCache has no native "list keys" or "remove by prefix" operation, so we
    // track keys ourselves purely to support RemoveByPrefixAsync (the cache-removal endpoint).
    private readonly ConcurrentDictionary<string, byte> _knownKeys = new();

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        memoryCache.TryGetValue(key, out string? value);
        return Task.FromResult(value);
    }

    public Task SetAsync(string key, string value, TimeSpan ttl, CancellationToken cancellationToken = default)
    {
        memoryCache.Set(key, value, ttl);
        _knownKeys[key] = 0;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        memoryCache.Remove(key);
        _knownKeys.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        foreach (var key in _knownKeys.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
        {
            memoryCache.Remove(key);
            _knownKeys.TryRemove(key, out _);
        }

        return Task.CompletedTask;
    }
}
