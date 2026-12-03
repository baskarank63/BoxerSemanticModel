namespace BoxerSemanticModel.Configuration;

/// <summary>
/// One database server connection. Unlike the earlier per-model design, this does NOT
/// name a specific model/database — "models" (semantic-models-api) are now discovered
/// dynamically by connecting to the server and listing its databases, Cube.js-style, so
/// multiple servers across different engines (PostgreSQL, MySQL, ClickHouse, SQL Server,
/// StarRocks) can each contribute their own set of models without maintaining a manual
/// per-database registry in configuration.
/// </summary>
public sealed class DatabaseServerOptions
{
    public required string Provider { get; set; }
    public required string ConnectionString { get; set; }
}

public sealed class DatabaseOptions
{
    public const string SectionName = "Databases";

    public List<DatabaseServerOptions> Servers { get; set; } = [];
}
