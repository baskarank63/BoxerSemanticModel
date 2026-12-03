namespace BoxerSemanticModel.Query;

public sealed record CompiledQuery(string Sql, IReadOnlyDictionary<string, object?> Parameters, IReadOnlyList<string> ResultColumns);
