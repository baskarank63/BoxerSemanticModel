namespace BoxerSemanticModel.Caching;

/// <summary>Used when <c>Cache:Enabled</c> is false: every lookup misses, every write/removal is a no-op.</summary>
public sealed class NullCacheBackend : ICacheBackend
{
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

    public Task SetAsync(string key, string value, TimeSpan ttl, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
