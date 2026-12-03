namespace BoxerSemanticModel.Query;

/// <summary>
/// Raised when a QueryRequest fails validation before compilation. Carries a machine-readable
/// snake_case <see cref="Code"/> so the error-handling layer (api-error-handling spec) can map
/// it to the documented status code / error code without re-deriving the reason.
/// </summary>
public sealed class QueryValidationException(string code, string message, string? field = null) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;

    public static QueryValidationException MissingModel() =>
        new("bad_request", "The model is required.", "model");

    /// <summary>
    /// `knownNames` is the candidate pool for the "Did you mean?" suggestion — dimension and
    /// measure names for a dimension/measure/filter-field lookup, calculation names for a
    /// calculation lookup. Never a merged pool: suggesting a measure name for a mistyped
    /// dimension would be a worse experience than no suggestion at all (design decision 3).
    /// </summary>
    public static QueryValidationException UnknownDimension(string field, IEnumerable<string>? knownNames = null) =>
        new("unknown_dimension", WithSuggestion($"The requested dimension '{field}' does not exist in the model.", field, knownNames), field);

    public static QueryValidationException UnknownMeasure(string field, IEnumerable<string>? knownNames = null) =>
        new("unknown_measure", WithSuggestion($"The requested measure '{field}' does not exist in the model.", field, knownNames), field);

    public static QueryValidationException UnknownFilterField(string field, IEnumerable<string>? knownNames = null) =>
        new("unknown_field", WithSuggestion($"The filter field '{field}' does not exist in the model.", field, knownNames), field);

    public static QueryValidationException UnknownCalculation(string name, IEnumerable<string>? knownNames = null) =>
        new("unknown_calculation", WithSuggestion($"The requested calculation '{name}' does not exist in the model.", name, knownNames), name);

    public static QueryValidationException UnsupportedOperator(string field, string op) =>
        new("invalid_filter_operator", $"The filter operator '{op}' is not supported.", field);

    public static QueryValidationException InvalidFilterGroup() =>
        new("invalid_filter_group", "The filter group contains invalid conditions.");

    public static QueryValidationException InvalidPagination(string field) =>
        new("bad_request", $"The {field} value must not be negative.", field);

    public static QueryValidationException NoJoinPath(string tableA, string tableB) =>
        new("no_join_path", $"No relationship (foreign key) was found to join '{tableA}' and '{tableB}'.");

    private static string WithSuggestion(string baseMessage, string field, IEnumerable<string>? knownNames)
    {
        if (knownNames is null)
        {
            return baseMessage;
        }

        var suggestion = DidYouMeanSuggester.Suggest(field, knownNames);
        return suggestion is null ? baseMessage : $"{baseMessage} Did you mean '{suggestion}'?";
    }
}
