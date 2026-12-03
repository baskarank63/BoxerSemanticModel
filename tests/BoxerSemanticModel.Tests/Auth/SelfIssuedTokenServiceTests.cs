using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using BoxerSemanticModel.Auth;
using BoxerSemanticModel.Configuration;
using Microsoft.Extensions.Options;
using Xunit;

namespace BoxerSemanticModel.Tests.Auth;

public sealed class SelfIssuedTokenServiceTests
{
    private const string ClientId = "test-client";
    private const string ClientSecret = "correct-horse-battery-staple";

    private static string HashSecret(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static SelfIssuedTokenService CreateService(int? lifetimeSeconds = null)
    {
        var options = new SelfIssuedTokenOptions
        {
            SigningKey = "this-is-a-test-signing-key-at-least-32-bytes-long",
            TokenLifetimeSeconds = lifetimeSeconds ?? 3600,
            Clients = [new ClientCredential { ClientId = ClientId, ClientSecretHash = HashSecret(ClientSecret) }],
        };

        return new SelfIssuedTokenService(Options.Create(options));
    }

    // task 11.5: valid credentials issue a token with the configured expiry
    [Fact]
    public void ValidCredentials_IssueTokenWithDefaultOneHourExpiry()
    {
        var service = CreateService();

        var issued = service.IssueToken(ClientId, ClientSecret);

        Assert.Equal(3600, issued.ExpiresInSeconds);
        Assert.NotEmpty(issued.AccessToken);
    }

    [Fact]
    public void ConfiguredExpiry_OverridesTheDefault()
    {
        var service = CreateService(lifetimeSeconds: 120);

        var issued = service.IssueToken(ClientId, ClientSecret);

        Assert.Equal(120, issued.ExpiresInSeconds);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(issued.AccessToken);
        var lifetime = jwt.ValidTo - jwt.ValidFrom;
        Assert.InRange(lifetime.TotalSeconds, 119, 121);
    }

    // task 11.6: invalid credentials return 401 (surfaced here as the domain exception the error mapper turns into 401)
    [Fact]
    public void UnknownClientId_ThrowsInvalidClientCredentials()
    {
        var service = CreateService();
        Assert.Throws<InvalidClientCredentialsException>(() => service.IssueToken("no-such-client", ClientSecret));
    }

    [Fact]
    public void WrongSecret_ThrowsInvalidClientCredentials()
    {
        var service = CreateService();
        Assert.Throws<InvalidClientCredentialsException>(() => service.IssueToken(ClientId, "wrong-secret"));
    }

    // task 11.9: the exception carries no secret material for logs to accidentally capture
    [Fact]
    public void InvalidCredentialsException_MessageContainsNoSecretMaterial()
    {
        var service = CreateService();
        var ex = Assert.Throws<InvalidClientCredentialsException>(() => service.IssueToken(ClientId, "wrong-secret"));

        Assert.DoesNotContain("wrong-secret", ex.Message);
        Assert.DoesNotContain(ClientSecret, ex.Message);
    }
}
