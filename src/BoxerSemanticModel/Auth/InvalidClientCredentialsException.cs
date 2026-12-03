namespace BoxerSemanticModel.Auth;

/// <summary>Raised when the token endpoint receives an unknown client ID or wrong secret (mapped to 401).</summary>
public sealed class InvalidClientCredentialsException() : Exception("The client ID or client secret is invalid.");
