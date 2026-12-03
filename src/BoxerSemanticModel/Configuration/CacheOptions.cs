namespace BoxerSemanticModel.Configuration;

public enum CacheBackendType
{
    Memory,
    Redis,
}

public enum CacheFailurePolicy
{
    /// <summary>On a cache-backend failure, fall back to direct execution and log the failure.</summary>
    FailOpen,

    /// <summary>On a cache-backend failure, return a controlled CACHE_UNAVAILABLE error instead of executing.</summary>
    FailClosed,
}

public sealed class CacheOptions
{
    public const string SectionName = "Cache";

    /// <summary>Master on/off switch. When false, every cache lookup is a miss and every write is a no-op — the app always executes live.</summary>
    public bool Enabled { get; set; } = true;

    public CacheBackendType Backend { get; set; } = CacheBackendType.Memory;

    /// <summary>Required when <see cref="Backend"/> is <see cref="CacheBackendType.Redis"/>.</summary>
    public string? ConnectionString { get; set; }

    public string InstanceName { get; set; } = "BoxerSemanticApi:";

    /// <summary>Applied uniformly to model-list, schema, and query-result cache entries.</summary>
    public int TimeToLiveSeconds { get; set; } = 300;

    public CacheFailurePolicy FailurePolicy { get; set; } = CacheFailurePolicy.FailOpen;
}
