using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BoxerSemanticModel.Tests.Integration;

/// <summary>
/// Boots the real ASP.NET Core pipeline (middleware, auth, controllers) with test-only
/// configuration — a syntactically valid but unreachable database server (connection
/// refused immediately: 127.0.0.1 on a port nothing listens on, rather than a
/// hostname that would incur a slow DNS-failure delay) and a real, fully
/// offline-testable self-issued token signing key/client.
/// </summary>
public sealed class BoxerApiFactory : WebApplicationFactory<Program>
{
    public const string TestClientId = "integration-test-client";
    public const string TestClientSecret = "integration-test-secret";
    public const string TestSigningKey = "integration-test-signing-key-at-least-32-bytes-long!!";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging => logging.AddConsole().SetMinimumLevel(LogLevel.Debug));
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Databases:Servers:0:Provider"] = "StarRocks",
                ["Databases:Servers:0:ConnectionString"] = "Server=127.0.0.1;Port=1;Database=testdb;Uid=test;Pwd=test;ConnectionTimeout=1;",

                ["Cache:Backend"] = "Memory",
                ["Cache:TimeToLiveSeconds"] = "60",
                ["Cache:FailurePolicy"] = "FailOpen",

                ["Query:TimeoutSeconds"] = "5",

                ["SelfIssuedToken:Issuer"] = "boxer-semantic-api",
                ["SelfIssuedToken:Audience"] = "boxer-semantic-api",
                ["SelfIssuedToken:SigningKey"] = TestSigningKey,
                ["SelfIssuedToken:TokenLifetimeSeconds"] = "3600",
                ["SelfIssuedToken:Clients:0:ClientId"] = TestClientId,
                ["SelfIssuedToken:Clients:0:ClientSecretHash"] = HashSecret(TestClientSecret),
            });
        });
    }

    public static string HashSecret(string secret)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(bytes);
    }
}
