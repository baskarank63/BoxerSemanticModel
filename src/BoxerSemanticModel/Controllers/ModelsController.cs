using BoxerSemanticModel.Caching;
using BoxerSemanticModel.ErrorHandling;
using BoxerSemanticModel.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BoxerSemanticModel.Controllers;

/// <summary>
/// V1 models and schema endpoints (semantic-models-api, semantic-schema-api specs).
/// Protected by OAuth2 bearer (api-authentication spec).
/// </summary>
[ApiController]
[Route("api/v1/models")]
[Authorize]
public sealed class ModelsController(IModelService modelService, ISchemaService schemaService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> ListModels(CancellationToken cancellationToken)
    {
        var result = await modelService.ListModelsAsync(cancellationToken);
        HttpContext.RecordDataSource(result.FromCache ? CacheDataSource.Cache : CacheDataSource.Database, result.CacheKey);
        return Ok(result.Value);
    }

    [HttpGet("{name}/schema")]
    public async Task<IActionResult> GetSchema(string name, CancellationToken cancellationToken)
    {
        HttpContext.Items[RequestLoggingMiddleware.ModelNameItemKey] = name;
        var result = await schemaService.GetSchemaAsync(name, cancellationToken);
        HttpContext.RecordDataSource(result.FromCache ? CacheDataSource.Cache : CacheDataSource.Database, result.CacheKey);
        return Ok(result.Value);
    }
}
