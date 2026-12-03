using BoxerSemanticModel.Auth;
using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Data;
using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;
using Microsoft.AspNetCore.Http;

namespace BoxerSemanticModel.ErrorHandling;

public sealed record MappedError(int StatusCode, string Code, string Detail, string? Sql = null);

/// <summary>
/// Maps known exceptions to (status code, snake_case error code, detail, sql) per the
/// api-error-handling spec's flat `{detail, sql, code}` envelope. `Sql` is populated only
/// for the two failure types that occur after a query compiled successfully
/// (<see cref="QueryExecutionFailedException"/>, <see cref="QueryTimeoutException"/>) —
/// every other case leaves it `null` by the record's default. Never includes connection
/// strings, credentials, or raw exception internals.
/// </summary>
public static class ErrorMapper
{
    public static MappedError Map(Exception exception) => exception switch
    {
        QueryValidationException e => new MappedError(StatusCodeFor(e.Code), e.Code, e.Message),
        ModelNotFoundException e => new MappedError(StatusCodes.Status404NotFound, "model_not_found", e.Message),
        DatabaseUnavailableException => new MappedError(StatusCodes.Status503ServiceUnavailable, "database_unavailable", "The configured database is currently unavailable."),
        CacheUnavailableException => new MappedError(StatusCodes.Status503ServiceUnavailable, "cache_unavailable", "The configured cache service is currently unavailable."),
        QueryTimeoutException e => new MappedError(StatusCodes.Status504GatewayTimeout, "db_timeout", "The query execution exceeded the configured timeout.", e.Sql),
        QueryExecutionFailedException e => new MappedError(StatusCodes.Status500InternalServerError, "query_execution_failed", "The query could not be executed.", e.Sql),
        InvalidClientCredentialsException => new MappedError(StatusCodes.Status401Unauthorized, "invalid_client_credentials", "The client ID or client secret is invalid."),
        _ => new MappedError(StatusCodes.Status500InternalServerError, "internal_server_error", "An unexpected error occurred while processing the request."),
    };

    private static int StatusCodeFor(string code) => code switch
    {
        "bad_request" => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status422UnprocessableEntity,
    };
}
