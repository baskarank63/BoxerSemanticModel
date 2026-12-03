using BoxerSemanticModel.Caching;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace BoxerSemanticModel.Tests.Caching;

public sealed class MemoryCacheBackendTests
{
    private static MemoryCacheBackend CreateBackend() => new(new MemoryCache(new MemoryCacheOptions()));

    // task 2.8 (memory half of the shared cache-backend contract)
    [Fact]
    public async Task SetThenGet_ReturnsTheStoredValue()
    {
        var backend = CreateBackend();
        await backend.SetAsync("key1", "value1", TimeSpan.FromMinutes(1));

        var result = await backend.GetAsync("key1");

        Assert.Equal("value1", result);
    }

    [Fact]
    public async Task Get_UnknownKey_ReturnsNull()
    {
        var backend = CreateBackend();
        Assert.Null(await backend.GetAsync("missing"));
    }

    [Fact]
    public async Task Remove_DeletesTheEntry()
    {
        var backend = CreateBackend();
        await backend.SetAsync("key1", "value1", TimeSpan.FromMinutes(1));
        await backend.RemoveAsync("key1");

        Assert.Null(await backend.GetAsync("key1"));
    }

    // task 2.9: entry is a miss after TTL elapses
    [Fact]
    public async Task Entry_IsAMiss_AfterTtlElapses()
    {
        var backend = CreateBackend();
        await backend.SetAsync("key1", "value1", TimeSpan.FromMilliseconds(50));

        await Task.Delay(200);

        Assert.Null(await backend.GetAsync("key1"));
    }

    // task 2.10: two different models' schema entries never collide
    [Fact]
    public async Task DifferentModelSchemaKeys_NeverCollide()
    {
        var backend = CreateBackend();
        await backend.SetAsync(CacheKeys.Schema("sales"), "sales-schema", TimeSpan.FromMinutes(1));
        await backend.SetAsync(CacheKeys.Schema("analytics"), "analytics-schema", TimeSpan.FromMinutes(1));

        Assert.Equal("sales-schema", await backend.GetAsync(CacheKeys.Schema("sales")));
        Assert.Equal("analytics-schema", await backend.GetAsync(CacheKeys.Schema("analytics")));
    }

    [Fact]
    public async Task RemoveByPrefix_ClearsOnlyMatchingKeys()
    {
        var backend = CreateBackend();
        await backend.SetAsync("schema:sales", "a", TimeSpan.FromMinutes(1));
        await backend.SetAsync("schema:analytics", "b", TimeSpan.FromMinutes(1));
        await backend.SetAsync("models:list", "c", TimeSpan.FromMinutes(1));

        await backend.RemoveByPrefixAsync("schema:");

        Assert.Null(await backend.GetAsync("schema:sales"));
        Assert.Null(await backend.GetAsync("schema:analytics"));
        Assert.Equal("c", await backend.GetAsync("models:list"));
    }

    [Fact]
    public async Task RemoveByEmptyPrefix_ClearsEverything()
    {
        var backend = CreateBackend();
        await backend.SetAsync("a", "1", TimeSpan.FromMinutes(1));
        await backend.SetAsync("b", "2", TimeSpan.FromMinutes(1));

        await backend.RemoveByPrefixAsync(string.Empty);

        Assert.Null(await backend.GetAsync("a"));
        Assert.Null(await backend.GetAsync("b"));
    }
}
