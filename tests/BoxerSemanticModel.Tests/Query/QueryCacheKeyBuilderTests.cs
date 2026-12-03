using BoxerSemanticModel.Query;
using BoxerSemanticModel.Tests.TestDoubles;
using Xunit;

namespace BoxerSemanticModel.Tests.Query;

public sealed class QueryCacheKeyBuilderTests
{
    private static QueryRequest SampleRequest() => new()
    {
        Model = "sales",
        Dimensions = ["sales.region"],
        Measures = ["sales.revenue"],
    };

    // task 5.8
    [Fact]
    public void SamePayload_AgainstDifferentConnections_ProducesDifferentKeys()
    {
        var schema = TestFixtures.SalesSchema();
        var providerA = new FakeDatabaseProvider("connection-a", schema);
        var providerB = new FakeDatabaseProvider("connection-b", schema);

        var keyA = QueryCacheKeyBuilder.Build(SampleRequest(), providerA);
        var keyB = QueryCacheKeyBuilder.Build(SampleRequest(), providerB);

        Assert.NotEqual(keyA, keyB);
    }

    [Fact]
    public void IdenticalPayloadAndConnection_ProducesTheSameKey()
    {
        var provider = new FakeDatabaseProvider("connection-a", TestFixtures.SalesSchema());

        var keyA = QueryCacheKeyBuilder.Build(SampleRequest(), provider);
        var keyB = QueryCacheKeyBuilder.Build(SampleRequest(), provider);

        Assert.Equal(keyA, keyB);
    }

    [Fact]
    public void DifferingFilters_ProduceDifferentKeys()
    {
        var provider = new FakeDatabaseProvider("connection-a", TestFixtures.SalesSchema());

        var requestA = SampleRequest() with { Filters = [new FilterCondition("sales.region", "=", "South")] };
        var requestB = SampleRequest() with { Filters = [new FilterCondition("sales.region", "=", "North")] };

        Assert.NotEqual(QueryCacheKeyBuilder.Build(requestA, provider), QueryCacheKeyBuilder.Build(requestB, provider));
    }

    // task 5.9: the cache key must never contain the literal connection string or a credential
    [Fact]
    public void CacheKey_NeverContainsConnectionIdentityOrRawConnectionString()
    {
        const string rawConnectionStringLookingValue = "Server=host;Uid=root;Pwd=SuperSecret123;";
        var provider = new FakeDatabaseProvider(rawConnectionStringLookingValue, TestFixtures.SalesSchema());

        var key = QueryCacheKeyBuilder.Build(SampleRequest(), provider);

        Assert.DoesNotContain("SuperSecret123", key);
        Assert.DoesNotContain(rawConnectionStringLookingValue, key);
        // The key is a hex-encoded SHA-256 hash: fixed length, no separators from the input.
        Assert.Equal(64, key.Length);
        Assert.Matches("^[0-9a-f]{64}$", key);
    }
}
