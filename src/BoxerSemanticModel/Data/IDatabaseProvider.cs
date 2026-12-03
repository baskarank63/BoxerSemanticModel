using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;

namespace BoxerSemanticModel.Data;

public sealed record QueryExecutionResult(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows);

/// <summary>
/// Resolves a named model to its configured connection, and prepares/executes schema and
/// query operations against it. A thin facade over one <see cref="IQueryPreparer"/> +
/// <see cref="IQueryExecutor"/> pair — the concrete pair is chosen per the model's
/// configured provider type (PostgreSQL, MySQL, or StarRocks via the MySQL-compatible
/// pair), each living in its own Data/&lt;ProviderType&gt; folder.
/// </summary>
public interface IDatabaseProvider
{
    /// <summary>A stable identity for the resolved connection, safe to use in cache keys/logs (never the raw connection string).</summary>
    string ConnectionIdentity { get; }

    string ConnectionType { get; }

    CompiledQuery Prepare(QueryRequest request, ModelSchema schema);

    Task<ModelSchema> GetSchemaAsync(string modelName, CancellationToken cancellationToken = default);

    Task<QueryExecutionResult> ExecuteQueryAsync(CompiledQuery query, TimeSpan timeout, CancellationToken cancellationToken = default);
}

/// <summary>Raised when a configured database/server cannot be reached (mapped to 503 DATABASE_UNAVAILABLE).</summary>
public sealed class DatabaseUnavailableException : Exception
{
    /// <summary>A specific model's database could not be reached.</summary>
    public DatabaseUnavailableException(string modelName, Exception inner)
        : base($"The configured database for model '{modelName}' is currently unavailable.", inner)
    {
    }

    /// <summary>A server connection (used for database discovery, before any specific model is resolved) could not be reached.</summary>
    public DatabaseUnavailableException(Exception inner)
        : base("The configured database server is currently unavailable.", inner)
    {
    }
}

/// <summary>
/// Raised when a compiled query is rejected by the database after successful compilation
/// (mapped to 500 query_execution_failed). Carries the compiled SQL that was attempted so
/// the error response can surface it in `sql` — the only failure category that does.
/// </summary>
public sealed class QueryExecutionFailedException(Exception inner, string sql) : Exception("The query could not be executed.", inner)
{
    public string Sql { get; } = sql;
}

/// <summary>
/// Raised when query execution exceeds the configured timeout (mapped to 504 db_timeout).
/// Carries the compiled SQL that was attempted, same as <see cref="QueryExecutionFailedException"/>.
/// </summary>
public sealed class QueryTimeoutException(string sql) : Exception("The query execution exceeded the configured timeout.")
{
    public string Sql { get; } = sql;
}
