using StackExchange.Redis;

namespace BoxerSemanticModel.Caching;

/// <summary>Redis cache backend. Connection details come from configuration (design decision 21).</summary>
public sealed class RedisCacheBackend(IConnectionMultiplexer connection, string instanceName) : ICacheBackend
{
    private IDatabase Db => connection.GetDatabase();

    private string Prefixed(string key) => $"{instanceName}{key}";

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            var value = await Db.StringGetAsync(Prefixed(key));
            return value.HasValue ? (string?)value : null;
        }
        catch (RedisConnectionException ex)
        {
            throw new CacheBackendUnavailableException("Redis", ex);
        }
        catch (RedisTimeoutException ex)
        {
            throw new CacheBackendUnavailableException("Redis", ex);
        }
    }

    public async Task SetAsync(string key, string value, TimeSpan ttl, CancellationToken cancellationToken = default)
    {
        try
        {
            await Db.StringSetAsync(Prefixed(key), value, ttl);
        }
        catch (RedisConnectionException ex)
        {
            throw new CacheBackendUnavailableException("Redis", ex);
        }
        catch (RedisTimeoutException ex)
        {
            throw new CacheBackendUnavailableException("Redis", ex);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            await Db.KeyDeleteAsync(Prefixed(key));
        }
        catch (RedisConnectionException ex)
        {
            throw new CacheBackendUnavailableException("Redis", ex);
        }
        catch (RedisTimeoutException ex)
        {
            throw new CacheBackendUnavailableException("Redis", ex);
        }
    }

    public async Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        try
        {
            var fullPrefix = Prefixed(prefix);
            var endpoints = connection.GetEndPoints();
            foreach (var endpoint in endpoints)
            {
                var server = connection.GetServer(endpoint);
                if (!server.IsReplica)
                {
                    var keys = server.Keys(pattern: $"{fullPrefix}*").ToArray();
                    if (keys.Length > 0)
                    {
                        await Db.KeyDeleteAsync(keys);
                    }
                }
            }
        }
        catch (RedisConnectionException ex)
        {
            throw new CacheBackendUnavailableException("Redis", ex);
        }
        catch (RedisTimeoutException ex)
        {
            throw new CacheBackendUnavailableException("Redis", ex);
        }
    }
}
