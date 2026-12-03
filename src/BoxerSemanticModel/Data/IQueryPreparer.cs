using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;

namespace BoxerSemanticModel.Data;

/// <summary>
/// Prepares (compiles) a validated <see cref="QueryRequest"/> into provider-specific SQL.
/// One implementation per provider folder (Data/PostgreSql, Data/MySql, ...) so each engine's
/// identifier quoting/parameter style lives next to the engine it targets.
/// </summary>
public interface IQueryPreparer
{
    CompiledQuery Prepare(QueryRequest request, ModelSchema schema);
}
