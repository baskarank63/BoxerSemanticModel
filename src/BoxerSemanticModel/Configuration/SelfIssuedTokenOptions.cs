namespace BoxerSemanticModel.Configuration;

/// <summary>
/// Configuration for this service's own client-credentials token issuance (self-issued
/// tokens). Originally designed to sit alongside a Keycloak-issued OAuth2 Authorization
/// Code Bearer token (design decision 22's dual-issuer model, per the real "BSL Semantic
/// API v2" OpenAPI contract), but the Keycloak half was removed — no Keycloak realm is
/// reachable from this environment — so self-issued tokens are the only bearer credential
/// this service currently validates.
/// </summary>
public sealed class SelfIssuedTokenOptions
{
    public const string SectionName = "SelfIssuedToken";

    /// <summary>The `iss` claim stamped on self-issued tokens.</summary>
    public string Issuer { get; set; } = "boxer-semantic-api";

    public string Audience { get; set; } = "boxer-semantic-api";

    /// <summary>Symmetric signing key. Must be provided via secret configuration, never hard-coded.</summary>
    public required string SigningKey { get; set; }

    /// <summary>Default 1 hour; overridable without a code change.</summary>
    public int TokenLifetimeSeconds { get; set; } = 3600;

    public List<ClientCredential> Clients { get; set; } = [];
}

public sealed class ClientCredential
{
    public required string ClientId { get; set; }

    /// <summary>Hashed secret. The raw secret is never stored or logged.</summary>
    public required string ClientSecretHash { get; set; }
}
