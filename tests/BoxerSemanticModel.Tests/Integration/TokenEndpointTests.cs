using System.Net;
using System.Net.Http.Json;
using BoxerSemanticModel.Models;
using Xunit;

namespace BoxerSemanticModel.Tests.Integration;

/// <summary>
/// The controller now exposes a mock/demo GET token endpoint (no credentials — "click
/// and get a token", since a real Keycloak realm isn't reachable from this environment).
/// The credentialed client_id/client_secret grant (api-token-issuance spec) still exists
/// at the service level — see <see cref="Auth.SelfIssuedTokenServiceTests"/> — just not
/// wired to an HTTP route right now.
/// </summary>
public sealed class TokenEndpointTests : IClassFixture<BoxerApiFactory>
{
    private readonly BoxerApiFactory _factory;

    public TokenEndpointTests(BoxerApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Get_IssuesATokenWithNoCredentialsRequired()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/token");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<TokenResponseDto>();
        Assert.NotNull(body);
        Assert.Equal("Bearer", body!.TokenType);
        Assert.Equal(3600, body.ExpiresIn);
        Assert.NotEmpty(body.AccessToken);
    }

    [Fact]
    public async Task TokenEndpoint_DoesNotRequireAuthentication()
    {
        var client = _factory.CreateClient();
        // No Authorization header at all.
        var response = await client.GetAsync("/api/v1/token");

        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
