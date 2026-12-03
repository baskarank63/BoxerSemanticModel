using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Xunit;

namespace BoxerSemanticModel.Tests.Integration;

public sealed class CacheRemovalEndpointTests : IClassFixture<BoxerApiFactory>
{
    private readonly BoxerApiFactory _factory;

    public CacheRemovalEndpointTests(BoxerApiFactory factory) => _factory = factory;

    // task 10.4
    [Fact]
    public async Task WithoutToken_Returns401()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsync("/api/v1/cache/clear", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // task 10.5 / 10.3: authenticated request succeeds with the health-shaped generic response
    [Fact]
    public async Task WithToken_ClearsCacheAndReturnsHealthShapedResponse()
    {
        var client = _factory.CreateClient();
        var tokenResponse = await client.GetAsync("/api/v1/token");
        var token = (await tokenResponse.Content.ReadFromJsonAsync<BoxerSemanticModel.Models.TokenResponseDto>())!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.PostAsync("/api/v1/cache/clear", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<Dictionary<string, object>>();
        Assert.True(body!.ContainsKey("status"));
    }
}
