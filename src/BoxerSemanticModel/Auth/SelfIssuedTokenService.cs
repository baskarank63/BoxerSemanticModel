using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using BoxerSemanticModel.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace BoxerSemanticModel.Auth;

public sealed record IssuedToken(string AccessToken, int ExpiresInSeconds);

/// <summary>
/// Issues self-signed bearer tokens for machine-to-machine clients (api-token-issuance spec),
/// as an alternative to the Keycloak Authorization Code flow used by interactive clients.
/// Default expiry is 1 hour, configurable via <see cref="SelfIssuedTokenOptions"/>.
/// </summary>
public interface ISelfIssuedTokenService
{
    /// <summary>Throws <see cref="InvalidClientCredentialsException"/> if the credentials don't match.</summary>
    IssuedToken IssueToken(string clientId, string clientSecret);

    /// <summary>
    /// Mock/demo mode: issues a token with no credential check at all — "click and get a
    /// token" for a UI that has no real client registry behind it. Not part of the
    /// api-token-issuance spec's client-credentials requirement; exists solely so this
    /// mock UI has something to authorize with in place of the unreachable Keycloak flow.
    /// </summary>
    IssuedToken IssueDemoToken();
}

public sealed class SelfIssuedTokenService(IOptions<SelfIssuedTokenOptions> options) : ISelfIssuedTokenService
{
    private const string DemoSubject = "demo-client";

    private readonly SelfIssuedTokenOptions _options = options.Value;

    public IssuedToken IssueToken(string clientId, string clientSecret)
    {
        var client = _options.Clients.FirstOrDefault(c => string.Equals(c.ClientId, clientId, StringComparison.Ordinal));
        if (client is null || !SecretMatches(clientSecret, client.ClientSecretHash))
        {
            // Client secret is never logged or echoed back (api-token-issuance:
            // "Client secret is never exposed in responses or logs") — this exception
            // carries no secret material, only a generic failure.
            throw new InvalidClientCredentialsException();
        }

        return IssueTokenFor(clientId);
    }

    public IssuedToken IssueDemoToken() => IssueTokenFor(DemoSubject);

    private IssuedToken IssueTokenFor(string subject)
    {
        var lifetime = TimeSpan.FromSeconds(_options.TokenLifetimeSeconds);
        var now = DateTime.UtcNow;

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: [new Claim("client_id", subject), new Claim(JwtRegisteredClaimNames.Sub, subject)],
            notBefore: now,
            expires: now.Add(lifetime),
            signingCredentials: credentials);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        return new IssuedToken(accessToken, (int)lifetime.TotalSeconds);
    }

    private static bool SecretMatches(string providedSecret, string storedHash)
    {
        var providedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(providedSecret)));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(providedHash.ToUpperInvariant()),
            Encoding.UTF8.GetBytes(storedHash.ToUpperInvariant()));
    }
}
