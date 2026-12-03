using System.Diagnostics;
using System.Text;
using BoxerSemanticModel.Caching;
using Microsoft.AspNetCore.Http;

namespace BoxerSemanticModel.ErrorHandling;

/// <summary>
/// Logs a start entry (including the request body, for POST/PUT/PATCH) before business
/// logic runs, and a completion entry (status, duration, data source, cache key) after
/// the response is built — api-error-handling: request start/completion logging
/// requirements. Controllers populate <see cref="DataSourceItemKey"/>/<see cref="CacheKeyItemKey"/>
/// in <c>HttpContext.Items</c> when they know the answer.
/// </summary>
public sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    public const string DataSourceItemKey = "DataSource";
    public const string CacheKeyItemKey = "CacheKey";
    public const string ModelNameItemKey = "ModelName";

    private const int MaxLoggedBodyLength = 4096;

    public async Task InvokeAsync(HttpContext context)
    {
        var requestId = context.Items.TryGetValue(RequestIdMiddleware.ItemKey, out var id) ? (string)id! : context.TraceIdentifier;

        var requestBody = await ReadRequestBodyAsync(context);

        logger.LogInformation(
            "V2 request start. RequestId={RequestId} Method={Method} Path={Path} Timestamp={Timestamp} Body={Body}",
            requestId, context.Request.Method, context.Request.Path,
            DateTimeOffset.UtcNow.ToString("O"), requestBody);

        var sw = Stopwatch.StartNew();
        await next(context);
        sw.Stop();

        var dataSource = context.Items.TryGetValue(DataSourceItemKey, out var ds) ? ds?.ToString() : null;
        var cacheKey = context.Items.TryGetValue(CacheKeyItemKey, out var ck) ? ck?.ToString() : null;
        var model = context.Items.TryGetValue(ModelNameItemKey, out var m) ? m?.ToString() : null;

        logger.LogInformation(
            "V2 request completion. RequestId={RequestId} Path={Path} Model={Model} StatusCode={StatusCode} DurationMs={DurationMs} DataSource={DataSource} CacheKey={CacheKey}",
            requestId, context.Request.Path, model, context.Response.StatusCode, sw.Elapsed.TotalMilliseconds,
            dataSource, cacheKey);
    }

    /// <summary>
    /// Buffers and reads the request body for logging (bounded length — this is a
    /// debugging aid, not a full audit trail), then rewinds the stream so model binding
    /// downstream still sees the full body. Only JSON bodies are captured; nothing here
    /// applies to the token endpoint, which takes no body at all.
    /// </summary>
    private static async Task<string?> ReadRequestBodyAsync(HttpContext context)
    {
        if (context.Request.ContentLength is null or 0 || !HttpMethods.IsPost(context.Request.Method) && !HttpMethods.IsPut(context.Request.Method) && !HttpMethods.IsPatch(context.Request.Method))
        {
            return null;
        }

        context.Request.EnableBuffering();

        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        context.Request.Body.Position = 0;

        return body.Length > MaxLoggedBodyLength ? body[..MaxLoggedBodyLength] + "...(truncated)" : body;
    }
}

public static class HttpContextCacheLoggingExtensions
{
    public static void RecordDataSource(this HttpContext context, CacheDataSource source, string? cacheKey)
    {
        context.Items[RequestLoggingMiddleware.DataSourceItemKey] = source == CacheDataSource.Cache ? "cache" : "database";
        if (cacheKey is not null)
        {
            context.Items[RequestLoggingMiddleware.CacheKeyItemKey] = cacheKey;
        }
    }
}
