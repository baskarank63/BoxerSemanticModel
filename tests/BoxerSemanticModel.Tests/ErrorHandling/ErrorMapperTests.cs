using BoxerSemanticModel.Auth;
using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Data;
using BoxerSemanticModel.ErrorHandling;
using BoxerSemanticModel.Query;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace BoxerSemanticModel.Tests.ErrorHandling;

public sealed class ErrorMapperTests
{
    [Theory]
    [InlineData(typeof(ModelNotFoundException), StatusCodes.Status404NotFound, "model_not_found")]
    [InlineData(typeof(DatabaseUnavailableException), StatusCodes.Status503ServiceUnavailable, "database_unavailable")]
    [InlineData(typeof(CacheUnavailableException), StatusCodes.Status503ServiceUnavailable, "cache_unavailable")]
    [InlineData(typeof(QueryTimeoutException), StatusCodes.Status504GatewayTimeout, "db_timeout")]
    [InlineData(typeof(QueryExecutionFailedException), StatusCodes.Status500InternalServerError, "query_execution_failed")]
    [InlineData(typeof(InvalidClientCredentialsException), StatusCodes.Status401Unauthorized, "invalid_client_credentials")]
    // task 9.6: error body shape is consistent across a representative sample of status codes
    public void KnownExceptions_MapToTheDocumentedStatusAndCode(Type exceptionType, int expectedStatus, string expectedCode)
    {
        var exception = CreateException(exceptionType);

        var mapped = ErrorMapper.Map(exception);

        Assert.Equal(expectedStatus, mapped.StatusCode);
        Assert.Equal(expectedCode, mapped.Code);
    }

    [Fact]
    public void QueryValidationException_MapsToItsOwnCode()
    {
        var mapped = ErrorMapper.Map(QueryValidationException.UnknownDimension("sales.bogus"));

        Assert.Equal(StatusCodes.Status422UnprocessableEntity, mapped.StatusCode);
        Assert.Equal("unknown_dimension", mapped.Code);
        Assert.Contains("sales.bogus", mapped.Detail);
    }

    [Fact]
    public void UnknownException_MapsToGenericInternalServerError()
    {
        var mapped = ErrorMapper.Map(new InvalidOperationException("some internal detail"));

        Assert.Equal(StatusCodes.Status500InternalServerError, mapped.StatusCode);
        Assert.Equal("internal_server_error", mapped.Code);
    }

    // tasks 7.6 / 9.7: mapped messages never leak connection strings, credentials, or raw exception internals
    [Fact]
    public void DatabaseUnavailable_MessageNeverContainsTheUnderlyingExceptionDetail()
    {
        var innerWithSecret = new Exception("Server=host;Uid=root;Pwd=SuperSecret123;");
        var mapped = ErrorMapper.Map(new DatabaseUnavailableException("sales", innerWithSecret));

        Assert.DoesNotContain("SuperSecret123", mapped.Detail);
        Assert.DoesNotContain("Pwd=", mapped.Detail);
    }

    [Fact]
    public void QueryExecutionFailed_MessageNeverContainsTheUnderlyingExceptionDetail()
    {
        var innerWithSecret = new Exception("raw driver stack trace with internal details");
        var mapped = ErrorMapper.Map(new QueryExecutionFailedException(innerWithSecret, "SELECT 1"));

        Assert.DoesNotContain("stack trace", mapped.Detail);
        Assert.DoesNotContain("internal details", mapped.Detail);
    }

    [Fact]
    public void QueryExecutionFailed_SurfacesTheCompiledSqlThatWasAttempted()
    {
        var mapped = ErrorMapper.Map(new QueryExecutionFailedException(new Exception("inner"), "SELECT \"sales\".\"revenue\" FROM \"sales\""));

        Assert.Equal("SELECT \"sales\".\"revenue\" FROM \"sales\"", mapped.Sql);
    }

    [Fact]
    public void QueryTimeout_SurfacesTheCompiledSqlThatWasAttempted()
    {
        var mapped = ErrorMapper.Map(new QueryTimeoutException("SELECT * FROM \"sales\""));

        Assert.Equal("SELECT * FROM \"sales\"", mapped.Sql);
    }

    [Fact]
    public void ValidationError_NeverSurfacesSql()
    {
        var mapped = ErrorMapper.Map(QueryValidationException.UnknownDimension("sales.bogus"));

        Assert.Null(mapped.Sql);
    }

    private static Exception CreateException(Type exceptionType)
    {
        if (exceptionType == typeof(ModelNotFoundException))
        {
            return new ModelNotFoundException("sales");
        }

        if (exceptionType == typeof(DatabaseUnavailableException))
        {
            return new DatabaseUnavailableException("sales", new Exception("inner"));
        }

        if (exceptionType == typeof(CacheUnavailableException))
        {
            return new CacheUnavailableException("Redis");
        }

        if (exceptionType == typeof(QueryTimeoutException))
        {
            return new QueryTimeoutException("SELECT 1");
        }

        if (exceptionType == typeof(QueryExecutionFailedException))
        {
            return new QueryExecutionFailedException(new Exception("inner"), "SELECT 1");
        }

        if (exceptionType == typeof(InvalidClientCredentialsException))
        {
            return new InvalidClientCredentialsException();
        }

        throw new NotSupportedException(exceptionType.Name);
    }
}
