using BoxerSemanticModel.Caching;
using BoxerSemanticModel.ErrorHandling;
using BoxerSemanticModel.Models;
using BoxerSemanticModel.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BoxerSemanticModel.Controllers;

/// <summary>
/// Endpoint exposing supported calendar types (Section 4.4.5 / calendar-types-api spec).
/// Protected by OAuth2 bearer (api-authentication spec).
/// </summary>
[ApiController]
[Route("api/v1/calendar_types")]
[Authorize]
public sealed class CalendarTypesController(ICalendarTypesService calendarTypesService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(CalendarTypesResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetCalendarTypes(CancellationToken cancellationToken)
    {
        var result = await calendarTypesService.GetCalendarTypesAsync(cancellationToken);
        HttpContext.RecordDataSource(result.FromCache ? CacheDataSource.Cache : CacheDataSource.Database, result.CacheKey);
        return Ok(result.Value);
    }
}
