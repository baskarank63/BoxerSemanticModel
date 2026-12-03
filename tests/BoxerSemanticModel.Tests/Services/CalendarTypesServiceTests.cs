using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Configuration;
using BoxerSemanticModel.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace BoxerSemanticModel.Tests.Services;

public sealed class CalendarTypesServiceTests
{
    [Fact]
    public async Task GetCalendarTypesAsync_ReturnsStandardCalendarTypes()
    {
        var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cacheBackend = new MemoryCacheBackend(memoryCache);
        var options = Options.Create(new CacheOptions { Enabled = true, FailurePolicy = CacheFailurePolicy.FailOpen, TimeToLiveSeconds = 60 });
        var cacheService = new CacheService(cacheBackend, options, NullLogger<CacheService>.Instance);
        var service = new CalendarTypesService(cacheService);

        var result = await service.GetCalendarTypesAsync();

        Assert.False(result.FromCache);
        Assert.NotNull(result.Value);
        Assert.Equal(2, result.Value.Count);
        Assert.Equal(2, result.Value.CalendarTypes.Count);
        Assert.Equal(1, result.Value.CalendarTypes[0].CalendarTypeId);
        Assert.Equal("Boxer Fiscal", result.Value.CalendarTypes[0].CalendarName);
        Assert.Equal(2, result.Value.CalendarTypes[1].CalendarTypeId);
        Assert.Equal("Gregorian", result.Value.CalendarTypes[1].CalendarName);
    }

    [Fact]
    public async Task GetCalendarTypesAsync_SecondCall_ReturnsFromCache()
    {
        var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cacheBackend = new MemoryCacheBackend(memoryCache);
        var options = Options.Create(new CacheOptions { Enabled = true, FailurePolicy = CacheFailurePolicy.FailOpen, TimeToLiveSeconds = 60 });
        var cacheService = new CacheService(cacheBackend, options, NullLogger<CacheService>.Instance);
        var service = new CalendarTypesService(cacheService);

        var first = await service.GetCalendarTypesAsync();
        Assert.False(first.FromCache);

        var second = await service.GetCalendarTypesAsync();
        Assert.True(second.FromCache);
        Assert.Equal(2, second.Value.Count);
    }
}
