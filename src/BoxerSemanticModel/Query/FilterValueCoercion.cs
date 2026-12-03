using System.Globalization;
using BoxerSemanticModel.Models;

namespace BoxerSemanticModel.Query;

/// <summary>
/// Coerces a filter value's .NET runtime type to match its target column's actual data
/// type before it's bound as a database parameter. Without this, a JSON string value
/// (e.g. `"value": "1"`) filtering an integer column binds as a text/varchar parameter,
/// and PostgreSQL — unlike MySQL/SQL Server, which coerce more leniently — rejects the
/// comparison outright (`operator does not exist: integer = text`) rather than casting
/// implicitly. Dialect-agnostic (shared by all three preparers), same as
/// <see cref="FilterOperators"/> — only identifier/parameter syntax stays per-dialect.
/// </summary>
public static class FilterValueCoercion
{
    public static object? Coerce(object? value, string field, ModelSchema schema) =>
        Coerce(value, ResolveColumnType(field, schema));

    public static object? Coerce(object? value, ColumnDataType? targetType) => (value, targetType) switch
    {
        (string s, ColumnDataType.Integer) when long.TryParse(s, CultureInfo.InvariantCulture, out var l) => l,
        (string s, ColumnDataType.Decimal) when decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        (string s, ColumnDataType.Boolean) when bool.TryParse(s, out var b) => b,
        ("1", ColumnDataType.Boolean) => true,
        ("0", ColumnDataType.Boolean) => false,
        (long l, ColumnDataType.Decimal) => (decimal)l,
        (double d, ColumnDataType.Integer) when d == Math.Truncate(d) => (long)d,
        _ => value,
    };

    private static ColumnDataType? ResolveColumnType(string dottedField, ModelSchema schema)
    {
        var parts = dottedField.Split('.', 2);
        if (parts.Length != 2)
        {
            return null;
        }

        var table = schema.Tables.FirstOrDefault(t => string.Equals(t.Name, parts[0], StringComparison.OrdinalIgnoreCase));
        var column = table?.Columns.FirstOrDefault(c => string.Equals(c.Name, parts[1], StringComparison.OrdinalIgnoreCase));
        return column?.DataType;
    }
}
