using BoxerSemanticModel.Caching;
using Moq;
using StackExchange.Redis;
using Xunit;

namespace BoxerSemanticModel.Tests.Caching;

/// <summary>
/// Unit tests against a mocked <see cref="IConnectionMultiplexer"/>/<see cref="IDatabase"/> —
/// this repo has no live Redis instance available, so these verify the backend's own
/// logic (key prefixing, failure translation) rather than end-to-end Redis behavior.
/// Full parity with <see cref="MemoryCacheBackendTests"/> against a real Redis server
/// is a manual/CI-environment verification step, not covered here.
/// </summary>
public sealed class RedisCacheBackendTests
{
    private static (Mock<IConnectionMultiplexer> Connection, Mock<IDatabase> Database) CreateMocks()
    {
        var database = new Mock<IDatabase>();
        var connection = new Mock<IConnectionMultiplexer>();
        connection.Setup(c => c.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);
        return (connection, database);
    }

    [Fact]
    public async Task GetAsync_PrefixesTheKeyWithInstanceName()
    {
        var (connection, database) = CreateMocks();
        database.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisValue.Null);

        var backend = new RedisCacheBackend(connection.Object, "BoxerSemanticApi:");
        await backend.GetAsync("models:list");

        database.Verify(d => d.StringGetAsync(
            It.Is<RedisKey>(k => k == "BoxerSemanticApi:models:list"),
            It.IsAny<CommandFlags>()));
    }

    [Fact]
    public async Task GetAsync_WhenRedisConnectionFails_ThrowsCacheBackendUnavailable()
    {
        var (connection, database) = CreateMocks();
        database.Setup(d => d.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
#pragma warning disable CS0618 // simplest constructor is obsolete in favor of one specifying CommandFlags; fine for a test double
            .ThrowsAsync(new RedisConnectionException(ConnectionFailureType.UnableToConnect, "connection refused"));
#pragma warning restore CS0618

        var backend = new RedisCacheBackend(connection.Object, "BoxerSemanticApi:");

        await Assert.ThrowsAsync<CacheBackendUnavailableException>(() => backend.GetAsync("models:list"));
    }

    [Fact]
    public async Task SetAsync_WritesWithThePrefixedKeyAndTtl()
    {
        // StackExchange.Redis 3.x resolves the plain `StringSetAsync(key, value, TimeSpan)` call
        // to its newer Expiration/ValueCondition-based overload rather than the classic
        // TimeSpan?/When one, per the XML docs for IDatabaseAsync.StringSetAsync.
        var (connection, database) = CreateMocks();
        database.Setup(d => d.StringSetAsync(It.IsAny<RedisKey>(), It.IsAny<RedisValue>(), It.IsAny<Expiration>(), It.IsAny<ValueCondition>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);

        var backend = new RedisCacheBackend(connection.Object, "BoxerSemanticApi:");
        await backend.SetAsync("schema:sales", "payload", TimeSpan.FromMinutes(5));

        database.Verify(d => d.StringSetAsync(
            It.Is<RedisKey>(k => k == "BoxerSemanticApi:schema:sales"),
            It.Is<RedisValue>(v => v == "payload"),
            It.IsAny<Expiration>(),
            It.IsAny<ValueCondition>(),
            It.IsAny<CommandFlags>()));
    }
}
