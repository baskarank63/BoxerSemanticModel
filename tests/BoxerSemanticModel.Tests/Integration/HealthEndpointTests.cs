using System.Net;
using System.Text.Json;
using Xunit;

namespace BoxerSemanticModel.Tests.Integration;

public sealed class HealthEndpointTests : IClassFixture<BoxerApiFactory>
{
    private readonly BoxerApiFactory _factory;

    public HealthEndpointTests(BoxerApiFactory factory) => _factory = factory;

    // semantic-health-api: health succeeds without a token, independent of the database
    [Fact]
    public async Task Health_Succeeds_WithoutAToken()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Response contract: { "status": "ok", "detail": "cache_<backend>=up" } — a genuine
    // cache-backend probe, not a hard-coded string (see HealthController.ProbeCacheAsync).
    [Fact]
    public async Task Health_ReportsCacheBackendStatusInDetail()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/health");
        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

        Assert.Equal("ok", body.GetProperty("status").GetString());
        Assert.Equal("cache_memory=up", body.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Health_ReturnsRequestIdHeader()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/health");

        Assert.True(response.Headers.Contains("X-Request-Id"));
    }
}
