using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BoxerSemanticModel.Models;
using Xunit;

namespace BoxerSemanticModel.Tests.Integration;

public sealed class CalendarTypesEndpointTests : IClassFixture<BoxerApiFactory>
{
    private readonly BoxerApiFactory _factory;

    public CalendarTypesEndpointTests(BoxerApiFactory factory) => _factory = factory;

    [Fact]
    public async Task WithoutToken_Returns401Unauthorized()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/v1/calendar_types");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorResponseDto>();
        Assert.NotNull(body);
        Assert.Equal("authentication_required", body.Code);
    }

    [Fact]
    public async Task WithToken_Returns200WithCalendarTypes()
    {
        var client = _factory.CreateClient();
        var tokenResponse = await client.GetAsync("/api/v1/token");
        var token = (await tokenResponse.Content.ReadFromJsonAsync<TokenResponseDto>())!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/calendar_types");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<CalendarTypesResponseDto>();
        Assert.NotNull(body);
        Assert.Equal(2, body.Count);
        Assert.Equal(2, body.CalendarTypes.Count);

        Assert.Equal(1, body.CalendarTypes[0].CalendarTypeId);
        Assert.Equal("Boxer Fiscal", body.CalendarTypes[0].CalendarName);

        Assert.Equal(2, body.CalendarTypes[1].CalendarTypeId);
        Assert.Equal("Gregorian", body.CalendarTypes[1].CalendarName);
    }

    [Fact]
    public async Task WithToken_ReturnsRequestIdHeader()
    {
        var client = _factory.CreateClient();
        var tokenResponse = await client.GetAsync("/api/v1/token");
        var token = (await tokenResponse.Content.ReadFromJsonAsync<TokenResponseDto>())!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/calendar_types");

        Assert.True(response.Headers.Contains("X-Request-Id"));
    }

    [Fact]
    public async Task ResponseJson_MatchesExactRequiredShape()
    {
        var client = _factory.CreateClient();
        var tokenResponse = await client.GetAsync("/api/v1/token");
        var token = (await tokenResponse.Content.ReadFromJsonAsync<TokenResponseDto>())!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.GetAsync("/api/v1/calendar_types");

        var jsonString = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(jsonString);
        var root = doc.RootElement;

        Assert.True(root.TryGetProperty("calendar_types", out var calendarTypesElement));
        Assert.True(root.TryGetProperty("count", out var countElement));
        Assert.Equal(2, countElement.GetInt32());
        Assert.Equal(JsonValueKind.Array, calendarTypesElement.ValueKind);
        Assert.Equal(2, calendarTypesElement.GetArrayLength());

        var first = calendarTypesElement[0];
        Assert.Equal(1, first.GetProperty("calendar_type_id").GetInt32());
        Assert.Equal("Boxer Fiscal", first.GetProperty("calendar_name").GetString());

        var second = calendarTypesElement[1];
        Assert.Equal(2, second.GetProperty("calendar_type_id").GetInt32());
        Assert.Equal("Gregorian", second.GetProperty("calendar_name").GetString());
    }
}
