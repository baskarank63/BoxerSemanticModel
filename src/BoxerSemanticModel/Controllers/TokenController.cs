using BoxerSemanticModel.Auth;
using BoxerSemanticModel.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BoxerSemanticModel.Controllers;

/// <summary>
/// Mock/demo token endpoint: GET, no credentials required — "click and get a token" for
/// a UI with no real client registry behind it (a real Keycloak realm isn't reachable
/// from this environment). This replaces the client-credentials POST for this mock UI;
/// <see cref="ISelfIssuedTokenService.IssueToken"/> still implements the spec'd
/// client-credentials grant for whenever a real client registry is wired up.
/// </summary>
[ApiController]
[Route("api/v1/token")]
[AllowAnonymous]
public sealed class TokenController(ISelfIssuedTokenService tokenService) : ControllerBase
{
    [HttpGet]
    public IActionResult IssueToken()
    {
        var issued = tokenService.IssueDemoToken();
        return Ok(new TokenResponseDto(issued.AccessToken, "Bearer", issued.ExpiresInSeconds));
    }
}
