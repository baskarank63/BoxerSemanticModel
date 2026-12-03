using System.Security.Cryptography;
using System.Text;
using BoxerSemanticModel.Configuration;
using BoxerSemanticModel.Data.MySql;
using BoxerSemanticModel.Data.PostgreSql;
using BoxerSemanticModel.Data.SqlServer;
using BoxerSemanticModel.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Npgsql;

namespace BoxerSemanticModel.Data;

/// <summary>Raised when a requested model name is not configured (mapped to 404 MODEL_NOT_FOUND).</summary>
public sealed class ModelNotFoundException(string modelName) : Exception($"The requested model '{modelName}' was not found.")
{
    public string ModelName { get; } = modelName;
}

public interface IDatabaseProviderResolver
{
    /// <summary>
    /// Discovers models (databases) across every configured server connection —
    /// Cube.js-style dynamic discovery, not a static registry. Throws
    /// <see cref="DatabaseUnavailableException"/> if a configured server can't be reached.
    /// </summary>
    Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds which configured server hosts the named database and returns a provider
    /// scoped to that specific database. Throws <see cref="ModelNotFoundException"/> if
    /// no configured server has a database by that name.
    /// </summary>
    Task<IDatabaseProvider> ResolveAsync(string modelName, CancellationToken cancellationToken = default);
}

/// <summary>
/// Maps each configured server's `Provider` string ("PostgreSql", "MySql", "StarRocks",
/// or "SqlServer") to the matching preparer + executor pair from that provider's own
/// folder under Data/ — each implemented independently, not through a shared base class,
/// since pagination syntax genuinely diverges (SQL Server has no `LIMIT`) — discovers
/// databases on it, and — on resolve — builds a new executor scoped to the specific
/// requested database (by cloning the server's connection string with the database name
/// substituted in).
/// </summary>
public sealed class DatabaseProviderResolver(IOptions<DatabaseOptions> options) : IDatabaseProviderResolver
{
    private readonly List<DatabaseServerOptions> _servers = options.Value.Servers;

    public async Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var models = new List<ModelInfo>();

        foreach (var server in _servers)
        {
            var executor = CreateExecutor(server);
            var databaseNames = await executor.ListDatabasesAsync(cancellationToken);
            models.AddRange(databaseNames.Select(name => new ModelInfo(name, $"{server.Provider} database '{name}'")));
        }

        return models;
    }

    public async Task<IDatabaseProvider> ResolveAsync(string modelName, CancellationToken cancellationToken = default)
    {
        foreach (var server in _servers)
        {
            var executor = CreateExecutor(server);
            var databaseNames = await executor.ListDatabasesAsync(cancellationToken);
            if (databaseNames.Contains(modelName, StringComparer.Ordinal))
            {
                var scopedConnectionString = WithDatabase(server.Provider, server.ConnectionString, modelName);
                var (preparer, scopedExecutor) = CreatePair(server.Provider, scopedConnectionString);
                return new DatabaseProvider(preparer, scopedExecutor, ComputeConnectionIdentity(scopedConnectionString));
            }
        }

        throw new ModelNotFoundException(modelName);
    }

    private static IQueryExecutor CreateExecutor(DatabaseServerOptions server) => server.Provider switch
    {
        "PostgreSql" => new PostgreSqlQueryExecutor(server.ConnectionString),
        "MySql" => new MySqlQueryExecutor(server.ConnectionString, "MySql"),
        "StarRocks" => new MySqlQueryExecutor(server.ConnectionString, "StarRocks"), // MySQL-wire-protocol compatible
        "SqlServer" => new SqlServerQueryExecutor(server.ConnectionString),
        _ => throw new NotSupportedException($"Database provider '{server.Provider}' is not supported."),
    };

    private static (IQueryPreparer Preparer, IQueryExecutor Executor) CreatePair(string provider, string connectionString) => provider switch
    {
        "PostgreSql" => (new PostgreSqlQueryPreparer(), new PostgreSqlQueryExecutor(connectionString)),
        "MySql" => (new MySqlQueryPreparer(), new MySqlQueryExecutor(connectionString, "MySql")),
        "StarRocks" => (new MySqlQueryPreparer(), new MySqlQueryExecutor(connectionString, "StarRocks")),
        "SqlServer" => (new SqlServerQueryPreparer(), new SqlServerQueryExecutor(connectionString)),
        _ => throw new NotSupportedException($"Database provider '{provider}' is not supported."),
    };

    /// <summary>Clones a server-level connection string with the target database name substituted in.</summary>
    private static string WithDatabase(string provider, string serverConnectionString, string databaseName) => provider switch
    {
        "PostgreSql" => new NpgsqlConnectionStringBuilder(serverConnectionString) { Database = databaseName }.ConnectionString,
        "MySql" or "StarRocks" => new MySqlConnectionStringBuilder(serverConnectionString) { Database = databaseName }.ConnectionString,
        "SqlServer" => new SqlConnectionStringBuilder(serverConnectionString) { InitialCatalog = databaseName }.ConnectionString,
        _ => throw new NotSupportedException($"Database provider '{provider}' is not supported."),
    };

    /// <summary>
    /// Non-reversible fingerprint of the connection (semantic-query-api: "Cache key never
    /// contains the raw connection string"). A hash cannot be inverted to recover the
    /// original connection string/credentials, while still uniquely identifying it.
    /// </summary>
    private static string ComputeConnectionIdentity(string connectionString)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(connectionString));
        return Convert.ToHexString(bytes)[..16];
    }
}
