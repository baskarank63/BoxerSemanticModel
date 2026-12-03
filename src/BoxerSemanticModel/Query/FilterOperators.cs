namespace BoxerSemanticModel.Query;

/// <summary>Allow-listed filter operators (semantic-query-api: "Query request validation rejects invalid ... operators").</summary>
public static class FilterOperators
{
    public static readonly IReadOnlyDictionary<string, string> SqlByOperator = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["="] = "=",
        ["!="] = "<>",
        [">"] = ">",
        [">="] = ">=",
        ["<"] = "<",
        ["<="] = "<=",
        ["like"] = "LIKE",
        ["in"] = "IN",
        ["not_in"] = "NOT IN",
    };

    public static bool IsSupported(string op) => SqlByOperator.ContainsKey(op);
}
