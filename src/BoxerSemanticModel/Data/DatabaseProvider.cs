using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;

namespace BoxerSemanticModel.Data;

/// <summary>Composes a preparer + executor pair (one provider folder's worth) behind the <see cref="IDatabaseProvider"/> facade.</summary>
public sealed class DatabaseProvider(IQueryPreparer preparer, IQueryExecutor executor, string connectionIdentity) : IDatabaseProvider
{
    public string ConnectionIdentity { get; } = connectionIdentity;

    public string ConnectionType => executor.ConnectionType;

    public CompiledQuery Prepare(QueryRequest request, ModelSchema schema) => preparer.Prepare(request, schema);

    public Task<ModelSchema> GetSchemaAsync(string modelName, CancellationToken cancellationToken = default) =>
        executor.GetSchemaAsync(modelName, cancellationToken);

    public Task<QueryExecutionResult> ExecuteQueryAsync(CompiledQuery query, TimeSpan timeout, CancellationToken cancellationToken = default) =>
        executor.ExecuteQueryAsync(query, timeout, cancellationToken);
}
