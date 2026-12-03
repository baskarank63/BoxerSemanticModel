using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BoxerSemanticModel.Models;
using Xunit;

namespace BoxerSemanticModel.Tests.Integration;

/// <summary>
/// Covers tasks 8.6-8.8 (and 11.7-11.8 for the self-issued half) against the real
/// ASP.NET Core pipeline. Tests that would require a successful Keycloak-issued token
/// are out of scope here — that needs live network access to the real identity
/// provider, which this sandbox doesn't have; only the self-issued-token success path
/// and the issuer-agnostic failure paths (missing/malformed/expired token) are exercised.
/// </summary>
public sealed class AuthenticationTests : IClassFixture<BoxerApiFactory>
{
    private readonly BoxerApiFactory _factory;

    public AuthenticationTests(BoxerApiFactory factory) => _factory = factory;

    public static IEnumerable<object[]> ProtectedEndpoints =>
    [
        [HttpMethod.Get, "/api/v1/models"],
        [HttpMethod.Get, "/api/v1/models/sales/schema"],
        [HttpMethod.Get, "/api/v1/calendar_types"],
        [HttpMethod.Post, "/api/v1/query"],
        [HttpMethod.Post, "/api/v1/cache/clear"],
    ];

    // task 8.6
    [Theory]
    [MemberData(nameof(ProtectedEndpoints))]
    public async Task ProtectedEndpoint_WithoutToken_Returns401(HttpMethod method, string path)
    {
        var client = _factory.CreateClient();
        var request = new HttpRequestMessage(method, path);
        if (method == HttpMethod.Post)
        {
            request.Content = JsonContent.Create(new { model = "sales" });
        }

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
        Assert.Equal("authentication_required", body!.Code);
    }

    // task 8.7: a token supplied only via query string is treated as unauthenticated
    [Fact]
    public async Task TokenInQueryString_IsNotHonored()
    {
        var (token, _) = await IssueSelfIssuedTokenAsync();
        var client = _factory.CreateClient();

        var response = await client.GetAsync($"/api/v1/models?access_token={token}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // task 8.8 (malformed token half)
    [Fact]
    public async Task MalformedToken_Returns401()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-jwt");

        var response = await client.GetAsync("/api/v1/models");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // task 11.8: an expired self-issued token is rejected
    [Fact]
    public async Task ExpiredSelfIssuedToken_Returns401()
    {
        // Comfortably past JwtBearer's default 5-minute clock-skew allowance, so this is
        // unambiguously expired rather than borderline.
        var (token, _) = await IssueSelfIssuedTokenAsync(lifetimeOverrideSeconds: -900);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/models");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // task 11.7: a self-issued token is accepted (i.e., authentication succeeds — reaching
    // past 401/403 into the business logic, which then fails on the unreachable test
    // database rather than on authentication).
    [Theory]
    [MemberData(nameof(ProtectedEndpoints))]
    public async Task ValidSelfIssuedToken_PassesAuthentication(HttpMethod method, string path)
    {
        var (token, _) = await IssueSelfIssuedTokenAsync();
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var request = new HttpRequestMessage(method, path);
        if (method == HttpMethod.Post && path == "/api/v1/query")
        {
            request.Content = JsonContent.Create(new { model = "sales", dimensions = new[] { "sales.region" } });
        }

        var response = await client.SendAsync(request);

        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task<(string Token, TokenResponseDto Response)> IssueSelfIssuedTokenAsync(int? lifetimeOverrideSeconds = null)
    {
        if (lifetimeOverrideSeconds is not null)
        {
            // Issue directly via the signing key so we can mint an already-expired token,
            // which the token endpoint itself would never do.
            var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
            var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(BoxerApiFactory.TestSigningKey));
            var creds = new Microsoft.IdentityModel.Tokens.SigningCredentials(key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256);
            var now = DateTime.UtcNow;
            var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
                issuer: "boxer-semantic-api",
                audience: "boxer-semantic-api",
                notBefore: now.AddSeconds(lifetimeOverrideSeconds.Value * 2),
                expires: now.AddSeconds(lifetimeOverrideSeconds.Value),
                signingCredentials: creds);
            var jwt = handler.WriteToken(token);
            return (jwt, new TokenResponseDto(jwt, "Bearer", 0));
        }

        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/v1/token");

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<TokenResponseDto>();
        return (body!.AccessToken, body);
    }
}
