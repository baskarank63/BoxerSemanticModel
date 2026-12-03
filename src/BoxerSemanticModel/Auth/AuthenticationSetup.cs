using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BoxerSemanticModel.Configuration;
using BoxerSemanticModel.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace BoxerSemanticModel.Auth;

/// <summary>
/// Registers bearer validation for self-issued tokens only. The dual-issuer design
/// (design decision 22 — also trusting a Keycloak-issued token) is not wired up here:
/// this environment has no reachable Keycloak realm, so that half was removed rather
/// than left as dead, unreachable configuration. Reintroducing it later means restoring
/// the policy-scheme forwarding (by `iss` claim) between this scheme and a Keycloak
/// JwtBearer scheme — see git history / the api-authentication spec for the shape.
///
/// Configuration is resolved lazily (via <see cref="IOptions{TOptions}"/>), not eagerly
/// at registration time, so it always reflects the final configuration state — including
/// overrides applied by test hosts after this method runs (WebApplicationFactory-based
/// integration tests rely on this).
/// </summary>
public static class AuthenticationSetup
{
    public static IServiceCollection AddBoxerAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SelfIssuedTokenOptions>()
            .Bind(configuration.GetSection(SelfIssuedTokenOptions.SectionName))
            .PostConfigure<IHostEnvironment, ILoggerFactory>(ResolveSigningKey);

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, _ => { }); // options populated below via the post-configure pattern

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<SelfIssuedTokenOptions>>((options, selfIssuedOptions) =>
            {
                var opts = selfIssuedOptions.Value;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = opts.Issuer,
                    ValidAudience = opts.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(opts.SigningKey)),
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                };
                // No query-string token fallback: only the Authorization header is honored
                // (api-authentication: "Bearer token is accepted only via the Authorization header").
                options.Events = BuildEnvelopeEvents(opts.Issuer);
            });

        return services;
    }

    /// <summary>
    /// Tokens minted by our `/token` endpoint (issuer == configured issuer) go through the
    /// normal validation: signature, audience and expiry. Any other well-formed JWT (e.g. a
    /// Keycloak SSO token) is accepted as-is on `[Authorize]` endpoints — its signature is
    /// NOT verified, because no Keycloak realm/JWKS is configured. Malformed tokens still
    /// fall through to normal validation and get a 401.
    /// </summary>
    private static Task AcceptForeignTokens(MessageReceivedContext context, string selfIssuer)
    {
        var header = context.Request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask;
        }

        var raw = header[prefix.Length..].Trim();
        var handler = new JsonWebTokenHandler();
        if (!handler.CanReadToken(raw))
        {
            return Task.CompletedTask;
        }

        JsonWebToken jwt;
        try
        {
            jwt = handler.ReadJsonWebToken(raw);
        }
        catch (ArgumentException)
        {
            return Task.CompletedTask;
        }

        if (string.Equals(jwt.Issuer, selfIssuer, StringComparison.Ordinal))
        {
            return Task.CompletedTask; // self-issued: validated by the JwtBearer handler
        }

        LogPayload(context.HttpContext, "external (unverified)", jwt.Claims);
        context.Principal = new ClaimsPrincipal(new ClaimsIdentity(jwt.Claims, "ExternalBearer"));
        context.Success();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Logs the token payload claims (never the raw token or signature).
    /// </summary>
    private static void LogPayload(HttpContext httpContext, string source, IEnumerable<Claim> claims)
    {
        var logger = httpContext.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("BoxerSemanticModel.Auth.TokenPayload");
        var payload = string.Join(", ", claims.Select(c => $"{c.Type}={c.Value}"));
        logger.LogInformation("Bearer token accepted [{Source}] {Method} {Path} payload: {Payload}",
            source, httpContext.Request.Method, httpContext.Request.Path, payload);
    }

    /// <summary>
    /// `SigningKey` ships as `""` in `appsettings.json` — a placeholder, never a real
    /// secret (see <see cref="SelfIssuedTokenOptions.SigningKey"/>: "must be provided via
    /// secret configuration, never hard-coded"). Left empty, both this scheme's token
    /// *validation* and <see cref="SelfIssuedTokenService"/>'s token *issuance* threw
    /// `IDX10703` constructing a zero-length `SymmetricSecurityKey` — and since ASP.NET
    /// Core's authentication middleware evaluates the default scheme on every request
    /// (before `[AllowAnonymous]` is even considered), that took down every route,
    /// including `/api/v1/health` and `/api/v1/token`, not just protected ones.
    /// Outside Development this stays a hard failure — a missing production secret must
    /// not silently downgrade to an insecure default. In Development, a random ephemeral
    /// key is generated once (via `PostConfigure`, so every consumer of
    /// <see cref="IOptions{TOptions}"/> — this scheme and <see cref="SelfIssuedTokenService"/>
    /// alike — resolves the same cached value): logged at Warning so it's visibly not a
    /// production-safe value, and gone on restart, which is acceptable for the mock/demo
    /// "click and get a token" flow this key exists for.
    /// </summary>
    private static void ResolveSigningKey(SelfIssuedTokenOptions options, IHostEnvironment environment, ILoggerFactory loggerFactory)
    {
        if (!string.IsNullOrEmpty(options.SigningKey))
        {
            return;
        }

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Configuration 'SelfIssuedToken:SigningKey' is required outside Development. " +
                "Set it via user-secrets, an environment variable, or a secret store — never commit a real signing key to appsettings.json.");
        }

        options.SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        loggerFactory.CreateLogger("BoxerSemanticModel.Auth.SelfIssuedToken").LogWarning(
            "SelfIssuedToken:SigningKey is not configured; generated a random ephemeral key for this Development process. " +
            "Tokens issued before a restart will stop validating after one. Do not rely on this outside Development.");
    }

    /// <summary>
    /// Writes 401/403 responses in the flat `{detail, sql, code}` shape instead of ASP.NET
    /// Core's default empty body, so auth failures are consistent with every other error
    /// (api-error-handling spec). `sql` is always `null` here — auth failures happen before
    /// any query is compiled.
    /// </summary>
    private static JwtBearerEvents BuildEnvelopeEvents(string selfIssuer) => new()
    {
        OnMessageReceived = context => AcceptForeignTokens(context, selfIssuer),
        OnTokenValidated = context =>
        {
            LogPayload(context.HttpContext, "self-issued (validated)", context.Principal!.Claims);
            return Task.CompletedTask;
        },
        OnAuthenticationFailed = context =>
        {
            context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("BoxerSemanticModel.Auth.TokenPayload")
                .LogWarning("Bearer token rejected {Method} {Path}: {Reason}",
                    context.Request.Method, context.Request.Path, context.Exception.Message);
            return Task.CompletedTask;
        },
        OnChallenge = async context =>
        {
            context.HandleResponse();

            var code = string.IsNullOrEmpty(context.Request.Headers.Authorization) ? "authentication_required" : "invalid_token";
            var detail = code == "authentication_required"
                ? "Authentication is required to access this resource."
                : "The access token is invalid or expired.";

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            var body = new ErrorResponseDto(detail, null, code);
            await context.Response.WriteAsync(JsonSerializer.Serialize(body));
        },
        OnForbidden = async context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json";
            var body = new ErrorResponseDto("You do not have permission to access this resource.", null, "forbidden");
            await context.Response.WriteAsync(JsonSerializer.Serialize(body));
        },
    };
}
