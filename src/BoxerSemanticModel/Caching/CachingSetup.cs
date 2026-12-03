using BoxerSemanticModel.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace BoxerSemanticModel.Caching;

public static class CachingSetup
{
    public static IServiceCollection AddBoxerCaching(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMemoryCache();

        services.AddOptions<CacheOptions>()
            .Bind(configuration.GetSection(CacheOptions.SectionName))
            .Validate(
                o => !o.Enabled || o.Backend != CacheBackendType.Redis || !string.IsNullOrWhiteSpace(o.ConnectionString),
                "Cache:ConnectionString is required when Cache:Enabled is true and Cache:Backend is Redis.")
            .ValidateOnStart();

        // Resolved lazily from IOptions<CacheOptions> at first use, not eagerly at
        // registration time — so it always reflects the final configuration (including
        // overrides applied by test hosts after this method runs).
        services.AddSingleton<ICacheBackend>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<CacheOptions>>().Value;

            if (!options.Enabled)
            {
                return new NullCacheBackend();
            }

            return options.Backend switch
            {
                CacheBackendType.Redis => new RedisCacheBackend(ConnectionMultiplexer.Connect(options.ConnectionString!), options.InstanceName),
                _ => new MemoryCacheBackend(sp.GetRequiredService<IMemoryCache>()),
            };
        });

        services.AddSingleton<ICacheService, CacheService>();
        return services;
    }
}
