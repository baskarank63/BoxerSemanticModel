using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace BoxerSemanticModel.Tests.Caching;

/// <summary>Supplements tasks 2.6/9.11: fail-open vs fail-closed behavior on a cache-backend failure.</summary>
public sealed class CacheServiceFailurePolicyTests
{
    private static CacheService CreateService(CacheFailurePolicy policy, Mock<ICacheBackend> backend)
    {
        var options = Options.Create(new CacheOptions { FailurePolicy = policy, TimeToLiveSeconds = 60 });
        return new CacheService(backend.Object, options, NullLogger<CacheService>.Instance);
    }

    [Fact]
    public async Task FailOpen_TreatsBackendFailureAsACacheMiss()
    {
        var backend = new Mock<ICacheBackend>();
        backend.Setup(b => b.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CacheBackendUnavailableException("Redis", new Exception("boom")));

        var service = CreateService(CacheFailurePolicy.FailOpen, backend);

        var result = await service.TryGetAsync<string>("key");

        Assert.Null(result);
    }

    [Fact]
    public async Task FailClosed_ThrowsCacheUnavailable()
    {
        var backend = new Mock<ICacheBackend>();
        backend.Setup(b => b.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new CacheBackendUnavailableException("Redis", new Exception("boom")));

        var service = CreateService(CacheFailurePolicy.FailClosed, backend);

        await Assert.ThrowsAsync<CacheUnavailableException>(() => service.TryGetAsync<string>("key"));
    }
}
