using BoxerSemanticModel.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BoxerSemanticModel.Controllers;

/// <summary>
/// Cache-removal endpoint (cache-removal-api spec): authenticated, responds with the
/// same generic object shape as GET /api/v1/health rather than a strictly-typed schema.
/// Route mirrors the real system's existing `POST /cache/clear` naming (design decision 18).
/// </summary>
[ApiController]
[Route("api/v1/cache")]
[Authorize]
public sealed class CacheController(ICacheService cacheService) : ControllerBase
{
    [HttpPost("clear")]
    public async Task<IActionResult> Clear(CancellationToken cancellationToken)
    {
        await cacheService.ClearAllAsync(cancellationToken);
        return Ok(new { status = "ok", cleared = true, timestamp = DateTimeOffset.UtcNow.ToString("O") });
    }
}
