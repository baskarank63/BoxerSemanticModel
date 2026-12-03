using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using BoxerSemanticModel.Models;
using Xunit;

namespace BoxerSemanticModel.Tests.Integration;

/// <summary>
/// Covers the api-error-handling spec's flat `{detail, sql, code}` shape end-to-end through
/// the real ASP.NET Core pipeline, including the malformed-JSON/wrong-type path that bypasses
/// <see cref="BoxerSemanticModel.ErrorHandling.ExceptionHandlingMiddleware"/> entirely (model
/// binding fails before the controller action runs) and previously fell through to ASP.NET
/// Core's default `ProblemDetails` body instead.
/// </summary>
public sealed class QueryErrorResponseTests : IClassFixture<BoxerApiFactory>
{
    private readonly BoxerApiFactory _factory;

    public QueryErrorResponseTests(BoxerApiFactory factory) => _factory = factory;

    [Fact]
    public async Task MalformedJsonBody_ReturnsTheFlatErrorShape_NotProblemDetails()
    {
        var client = await AuthenticatedClientAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/query")
        {
            Content = new StringContent("{not valid json", Encoding.UTF8, "application/json"),
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
        Assert.Equal("bad_request", body!.Code);
        Assert.Null(body.Sql);
    }

    [Fact]
    public async Task WrongJsonType_ReturnsTheFlatErrorShape_NotProblemDetails()
    {
        var client = await AuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/v1/query", new { model = "sales", limit = "abc" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
        Assert.Equal("bad_request", body!.Code);
    }

    // The test factory's configured database is unreachable by design (BoxerApiFactory), so
    // resolving any model — even one that would otherwise exist — fails at the "can we reach
    // the server to discover it" step, before a model-not-found distinction is even possible.
    [Fact]
    public async Task UnreachableDatabase_ReturnsTheFlatErrorShape()
    {
        var client = await AuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/v1/query", new { model = "does-not-exist" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
        Assert.Equal("database_unavailable", body!.Code);
        Assert.Null(body.Sql);
    }

    private async Task<HttpClient> AuthenticatedClientAsync()
    {
        var client = _factory.CreateClient();
        var tokenResponse = await client.GetAsync("/api/v1/token");
        var token = (await tokenResponse.Content.ReadFromJsonAsync<TokenResponseDto>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
