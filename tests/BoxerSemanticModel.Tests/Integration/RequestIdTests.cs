using System.Net.Http.Json;
using BoxerSemanticModel.Models;
using Xunit;

namespace BoxerSemanticModel.Tests.Integration;

public sealed class RequestIdTests : IClassFixture<BoxerApiFactory>
{
    private readonly BoxerApiFactory _factory;

    public RequestIdTests(BoxerApiFactory factory) => _factory = factory;

    // task 9.8: the request ID lives only in the X-Request-Id header now (api-error-handling
    // spec, design decision 1) — the flat {detail, sql, code} error body has no room for it.
    [Fact]
    public async Task ErrorResponse_CarriesRequestIdOnlyViaHeader_NotInTheBody()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/models"); // 401: no token

        Assert.Single(response.Headers.GetValues("X-Request-Id"));
        var body = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();

        Assert.NotNull(body);
        Assert.Equal("authentication_required", body!.Code);
    }

    [Fact]
    public async Task InboundRequestId_IsPropagatedToTheResponse()
    {
        var client = _factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health");
        request.Headers.Add("X-Request-Id", "caller-supplied-id-123");

        var response = await client.SendAsync(request);

        Assert.Equal("caller-supplied-id-123", response.Headers.GetValues("X-Request-Id").Single());
    }
}
