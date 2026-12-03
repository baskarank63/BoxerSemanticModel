using System.Text.Json;
using System.Text.Json.Serialization;

namespace BoxerSemanticModel.Query;

/// <summary>
/// A node in the filter tree: either a leaf <see cref="FilterCondition"/> or a
/// <see cref="FilterGroup"/> of AND/OR-combined child nodes (semantic-query-api spec:
/// "Nested AND/OR filter groups are supported").
/// </summary>
[JsonConverter(typeof(FilterNodeJsonConverter))]
public abstract record FilterNode;

public sealed record FilterCondition(string Field, string Op, object? Value) : FilterNode;

public enum FilterGroupOperator
{
    And,
    Or,
}

public sealed record FilterGroup(FilterGroupOperator Operator, IReadOnlyList<FilterNode> Conditions) : FilterNode;

/// <summary>
/// Discriminates a JSON object into <see cref="FilterCondition"/> (has "field"/"op") or
/// <see cref="FilterGroup"/> (has "operator"/"conditions") — mirrors the real system's
/// FilterCondition/FilterGroup `anyOf` schema.
/// </summary>
public sealed class FilterNodeJsonConverter : JsonConverter<FilterNode>
{
    public override FilterNode? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;

        if (root.TryGetProperty("operator", out var operatorProp) && root.TryGetProperty("conditions", out var conditionsProp))
        {
            var op = operatorProp.GetString()?.Equals("OR", StringComparison.OrdinalIgnoreCase) == true
                ? FilterGroupOperator.Or
                : FilterGroupOperator.And;

            var children = new List<FilterNode>();
            foreach (var child in conditionsProp.EnumerateArray())
            {
                var node = JsonSerializer.Deserialize<FilterNode>(child.GetRawText(), options);
                if (node is not null)
                {
                    children.Add(node);
                }
            }

            return new FilterGroup(op, children);
        }

        if (root.TryGetProperty("field", out var fieldProp))
        {
            var field = fieldProp.GetString() ?? throw new JsonException("Filter condition 'field' must be a string.");
            var op = root.TryGetProperty("op", out var opProp) ? opProp.GetString() ?? "=" : "=";
            object? value = root.TryGetProperty("value", out var valueProp)
                ? ReadValue(valueProp)
                : null;

            return new FilterCondition(field, op, value);
        }

        throw new JsonException("Filter node must have either 'field'/'op' (a condition) or 'operator'/'conditions' (a group).");
    }

    /// <summary>
    /// An array value (e.g. `"value": [0, 1]` for `op: "in"`) becomes a `List&lt;object?&gt;`
    /// of its own recursively-read elements — not the raw JSON text. Without this, an
    /// array value fell through to the `GetRawText()` default below and was bound as the
    /// literal string `"[0,1]"`, and the `in`/`not_in` operators had no list to expand
    /// into a parenthesized parameter list at all.
    /// </summary>
    private static object? ReadValue(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        // Cast the `long` branch to `object` explicitly — without it, C#'s ternary type
        // unification picks `double` as the common type of `long`/`double` and silently
        // widens every integer value to a double, even on the TryGetInt64 success path.
        JsonValueKind.Number => element.TryGetInt64(out var l) ? (object)l : element.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        JsonValueKind.Array => element.EnumerateArray().Select(ReadValue).ToList(),
        _ => element.GetRawText(),
    };

    public override void Write(Utf8JsonWriter writer, FilterNode value, JsonSerializerOptions options)
    {
        switch (value)
        {
            case FilterCondition c:
                writer.WriteStartObject();
                writer.WriteString("field", c.Field);
                writer.WriteString("op", c.Op);
                writer.WritePropertyName("value");
                JsonSerializer.Serialize(writer, c.Value, options);
                writer.WriteEndObject();
                break;
            case FilterGroup g:
                writer.WriteStartObject();
                writer.WriteString("operator", g.Operator == FilterGroupOperator.Or ? "OR" : "AND");
                writer.WritePropertyName("conditions");
                writer.WriteStartArray();
                foreach (var child in g.Conditions)
                {
                    Write(writer, child, options);
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
                break;
        }
    }
}
