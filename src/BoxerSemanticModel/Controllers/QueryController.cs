using BoxerSemanticModel.Caching;
using BoxerSemanticModel.ErrorHandling;
using BoxerSemanticModel.Query;
using BoxerSemanticModel.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BoxerSemanticModel.Controllers;

/// <summary>V1 query endpoint (semantic-query-api spec). Protected by OAuth2 bearer.</summary>
[ApiController]
[Route("api/v1/query")]
[Authorize]
public sealed class QueryController(IQueryService queryService) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Query([FromBody] QueryRequest request, CancellationToken cancellationToken)
    {
        HttpContext.Items[RequestLoggingMiddleware.ModelNameItemKey] = request.Model;
        var result = await queryService.ExecuteAsync(request, cancellationToken);
        HttpContext.RecordDataSource(result.FromCache ? CacheDataSource.Cache : CacheDataSource.Database, result.CacheKey);
        return Ok(result.Value);
    }
}
