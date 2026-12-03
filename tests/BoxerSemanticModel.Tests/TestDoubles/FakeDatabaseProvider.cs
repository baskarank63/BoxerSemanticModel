using BoxerSemanticModel.Data;
using BoxerSemanticModel.Data.MySql;
using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;

namespace BoxerSemanticModel.Tests.TestDoubles;

public sealed class FakeDatabaseProvider(string connectionIdentity, ModelSchema schema, IReadOnlyList<IReadOnlyDictionary<string, object?>>? rows = null) : IDatabaseProvider
{
    private static readonly MySqlQueryPreparer Preparer = new();

    public string ConnectionType => "StarRocks";
    public string ConnectionIdentity { get; } = connectionIdentity;

    public CompiledQuery Prepare(QueryRequest request, ModelSchema modelSchema) => Preparer.Prepare(request, modelSchema);

    public Task<ModelSchema> GetSchemaAsync(string modelName, CancellationToken cancellationToken = default) =>
        Task.FromResult(schema);

    public Task<QueryExecutionResult> ExecuteQueryAsync(CompiledQuery query, TimeSpan timeout, CancellationToken cancellationToken = default) =>
        Task.FromResult(new QueryExecutionResult(query.ResultColumns, rows ?? []));
}
