using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;

namespace BoxerSemanticModel.Data;

/// <summary>
/// Connects to one provider's database and runs schema introspection / compiled queries
/// against it. One implementation per provider folder (Data/PostgreSql, Data/MySql, ...).
/// </summary>
public interface IQueryExecutor
{
    string ConnectionType { get; }

    /// <summary>
    /// Lists the databases visible on this server connection — these are the "models"
    /// surfaced by GET /api/v1/models. Throws <see cref="DatabaseUnavailableException"/>
    /// if the server cannot be reached.
    /// </summary>
    Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default);

    /// <summary>Throws <see cref="DatabaseUnavailableException"/> if the connection cannot be established.</summary>
    Task<ModelSchema> GetSchemaAsync(string modelName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Throws <see cref="DatabaseUnavailableException"/>, <see cref="QueryExecutionFailedException"/>,
    /// or <see cref="QueryTimeoutException"/>.
    /// </summary>
    Task<QueryExecutionResult> ExecuteQueryAsync(CompiledQuery query, TimeSpan timeout, CancellationToken cancellationToken = default);
}
