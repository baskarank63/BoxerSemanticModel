using Microsoft.AspNetCore.Http;

namespace BoxerSemanticModel.ErrorHandling;

/// <summary>
/// Assigns (or propagates an inbound) X-Request-Id for every request, per
/// api-error-handling: "Every request carries a correlation/request identifier".
/// </summary>
public sealed class RequestIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Request-Id";
    public const string ItemKey = "RequestId";

    public async Task InvokeAsync(HttpContext context)
    {
        var requestId = context.Request.Headers.TryGetValue(HeaderName, out var inbound) && !string.IsNullOrWhiteSpace(inbound)
            ? inbound.ToString()
            : Guid.NewGuid().ToString("N");

        context.Items[ItemKey] = requestId;
        context.Response.Headers[HeaderName] = requestId;

        await next(context);
    }
}
