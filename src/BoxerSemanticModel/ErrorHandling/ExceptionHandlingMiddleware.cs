using System.Text.Json;
using BoxerSemanticModel.Models;
using Microsoft.AspNetCore.Http;

namespace BoxerSemanticModel.ErrorHandling;

/// <summary>
/// Single exception-handling layer shared by all V1 routes (api-error-handling spec).
/// Builds the flat `{ detail, sql, code }` body, selects the status code by failure
/// category, and logs full exception detail server-side while excluding it (and secrets)
/// from the client-facing response. The correlation/request ID is not duplicated into this
/// body — it's carried solely by the `X-Request-Id` response header (set by
/// <see cref="RequestIdMiddleware"/> on every response, error or not).
/// </summary>
public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            var requestId = context.Items.TryGetValue(RequestIdMiddleware.ItemKey, out var id) ? (string)id! : context.TraceIdentifier;
            var mapped = ErrorMapper.Map(ex);

            logger.LogError(ex,
                "Unhandled exception on {Method} {Path}. RequestId={RequestId} Code={Code}",
                context.Request.Method, context.Request.Path, requestId, mapped.Code);

            var body = new ErrorResponseDto(mapped.Detail, mapped.Sql, mapped.Code);

            context.Response.StatusCode = mapped.StatusCode;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(body));
        }
    }
}
