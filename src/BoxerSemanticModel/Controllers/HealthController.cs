using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BoxerSemanticModel.Controllers;

/// <summary>
/// V1 health endpoint (semantic-health-api spec): public, never touches the
/// query/schema pipeline or a model database connection. It does probe the configured
/// cache backend — the documented contract's `detail` field reports live dependency
/// status (`"cache_redis=up; metrics_redis=up"` in the reference example), which
/// supersedes design decision 10's original "no cache call by default" scoping.
/// There is no separate metrics store in this codebase to report a `metrics_redis`
/// entry for — omitted rather than fabricated, per the same "no hard-coded/fabricated
/// values" rule every other endpoint in this API follows.
/// </summary>
[ApiController]
[Route("api/v1/health")]
[AllowAnonymous]
public sealed class HealthController(ICacheBackend cacheBackend, IOptions<CacheOptions> cacheOptions) : ControllerBase
{
    private const string ProbeKey = "__health_probe__";

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Ok(new { status = "ok", detail = await ProbeCacheAsync(cancellationToken) });

    private async Task<string> ProbeCacheAsync(CancellationToken cancellationToken)
    {
        var options = cacheOptions.Value;
        var label = !options.Enabled ? "cache" : options.Backend switch
        {
            CacheBackendType.Redis => "cache_redis",
            _ => "cache_memory",
        };

        try
        {
            // A lookup, not a write — cheap, and sufficient to prove the backend is reachable.
            await cacheBackend.GetAsync(ProbeKey, cancellationToken);
            return $"{label}=up";
        }
        catch (CacheBackendUnavailableException)
        {
            return $"{label}=down";
        }
    }
}
