namespace BoxerSemanticModel.Models;

public enum ColumnDataType
{
    String,
    Integer,
    Decimal,
    Date,
    Boolean,
    Other,
}

/// <summary>
/// One column, enriched with nullability/precision (for building the dimension/measure
/// catalog response) and a suggested default aggregation (design decision 20).
/// </summary>
public sealed record ColumnInfo(
    string Name,
    ColumnDataType DataType,
    bool IsNullable = true,
    int? Precision = null,
    int? Scale = null)
{
    public IReadOnlyList<string> SuggestedAggregations => DataType switch
    {
        ColumnDataType.String => ["COUNT"],
        ColumnDataType.Integer => ["SUM", "COUNT"],
        ColumnDataType.Decimal => ["SUM"],
        _ => [],
    };

    /// <summary>Cube.js-style dimensions are the non-numeric, groupable columns.</summary>
    public bool IsDimension => DataType is ColumnDataType.String or ColumnDataType.Date or ColumnDataType.Boolean or ColumnDataType.Other;

    /// <summary>Cube.js-style measures are the numeric, aggregatable columns.</summary>
    public bool IsMeasure => DataType is ColumnDataType.Integer or ColumnDataType.Decimal;

    /// <summary>A SQL-flavored type string for the catalog response, e.g. "string", "integer", "decimal(38, 6)".</summary>
    public string CatalogTypeName => DataType switch
    {
        ColumnDataType.String => "string",
        ColumnDataType.Integer => "integer",
        ColumnDataType.Decimal => Precision is int p && Scale is int s ? $"decimal({p}, {s})" : "decimal",
        ColumnDataType.Date => "date",
        ColumnDataType.Boolean => "boolean",
        _ => "string",
    };
}

public sealed record TableInfo(string Name, IReadOnlyList<ColumnInfo> Columns);

/// <summary>A foreign-key relationship discovered between two tables during schema introspection.</summary>
public sealed record RelationshipInfo(string FromTable, string FromColumn, string ToTable, string ToColumn);

/// <summary>The resolved schema for one model (semantic-schema-api spec).</summary>
public sealed record ModelSchema(string ModelName, IReadOnlyList<TableInfo> Tables, IReadOnlyList<RelationshipInfo> Relationships)
{
    public ModelSchema(string ModelName, IReadOnlyList<TableInfo> Tables)
        : this(ModelName, Tables, [])
    {
    }

    /// <summary>
    /// Fields are referenced in dotted form, e.g. "sales.region" (table.column).
    /// Used to validate dimensions/measures/filter fields before query compilation.
    /// </summary>
    public bool HasField(string dottedField)
    {
        var parts = dottedField.Split('.', 2);
        if (parts.Length != 2)
        {
            return false;
        }

        var (table, column) = (parts[0], parts[1]);
        return Tables.Any(t =>
            string.Equals(t.Name, table, StringComparison.OrdinalIgnoreCase) &&
            t.Columns.Any(c => string.Equals(c.Name, column, StringComparison.OrdinalIgnoreCase)));
    }
}

public sealed record ModelInfo(string Name, string? Description);
