using BoxerSemanticModel.Models;

namespace BoxerSemanticModel.Services;

/// <summary>
/// Builds the dimension/measure/calculation catalog response from a resolved
/// <see cref="ModelSchema"/>. Split out from <see cref="SchemaService"/> so the mapping
/// logic is unit-testable without a live database/cache/resolver.
/// </summary>
public static class SchemaCatalogBuilder
{
    public static SchemaResponseDto Build(ModelSchema schema)
    {
        var dimensions = new List<CatalogDimensionDto>();
        var measures = new List<CatalogMeasureDto>();
        var calculations = new List<CatalogCalculationDto>();

        foreach (var table in schema.Tables)
        {
            var measureFields = new List<string>();

            foreach (var column in table.Columns)
            {
                var fieldName = $"{table.Name}.{column.Name}";

                if (column.IsMeasure)
                {
                    measures.Add(new CatalogMeasureDto(fieldName, column.CatalogTypeName, column.IsNullable, SourceModel: null));
                    calculations.AddRange(BuildCalculations(fieldName, column));
                    measureFields.Add(fieldName);
                }
                else
                {
                    dimensions.Add(new CatalogDimensionDto(fieldName, column.CatalogTypeName, column.IsNullable, SourceModel: null));
                }
            }

            if (measureFields.Count >= 2)
            {
                calculations.Add(BuildCountRatioCalculation(table.Name, measureFields[0], measureFields[1]));
            }
        }

        // No per-model configuration source exists yet for cross-model federation
        // (source_model) — left null rather than guessed. See design note in SchemaService.
        // `required_filters` is reintroduced (reversing v2 decision 35) with a concrete
        // default: calendar-backed models are constrained by their calendar type
        // (fiscal vs Gregorian), so clients must filter on `calendar_type_id`.
        return new SchemaResponseDto(
            schema.ModelName,
            dimensions,
            measures,
            calculations,
            RequiredFilters: new[] { "calendar_type_id" });
    }

    /// <summary>
    /// One calculation per suggested aggregation on a measure (design decision 20:
    /// integer→SUM+COUNT, decimal→SUM) — e.g. `sales.revenue` produces `sales.revenue_sum`.
    /// These are single-aggregation calculations, not hand-authored cross-field formulas.
    /// </summary>
    private static IEnumerable<CatalogCalculationDto> BuildCalculations(string fieldName, ColumnInfo column)
    {
        foreach (var aggregation in column.SuggestedAggregations)
        {
            var isSum = aggregation is "SUM";
            var suffix = aggregation.ToLowerInvariant();
            var label = isSum ? $"Sum of {column.Name}" : $"Count of {column.Name}";
            var decimals = isSum && column.DataType is ColumnDataType.Decimal ? column.Scale ?? 2 : 0;

            yield return new CatalogCalculationDto(
                Name: $"{fieldName}_{suffix}",
                Label: label,
                Formula: $"{aggregation}({fieldName})",
                Inputs: [fieldName],
                Format: "number",
                Decimals: decimals,
                // COUNT always returns a non-null whole number; SUM keeps the source
                // column's own type (and can be null if every input row is null).
                Type: isSum ? column.CatalogTypeName : "integer",
                SourceModel: null);
        }
    }

    /// <summary>
    /// A two-input calculation pairing a table's first two measure columns (in declared
    /// order) as `COUNT(first) / COUNT(second)` — e.g. a fill/match rate between two
    /// counted fields. One per table with 2+ measures, generated from the first two only.
    /// This is a literal implementation of an explicit product request ("first columns,
    /// COUNT(first)/COUNT(second)") rather than a derived heuristic — the exact pairing
    /// rule is easy to revisit if a different pairing was intended.
    /// </summary>
    private static CatalogCalculationDto BuildCountRatioCalculation(string tableName, string fieldA, string fieldB)
    {
        var columnA = fieldA[(tableName.Length + 1)..];
        var columnB = fieldB[(tableName.Length + 1)..];

        return new CatalogCalculationDto(
            Name: $"{tableName}.{columnA}_to_{columnB}_count_ratio",
            Label: $"{columnA} vs {columnB} (count ratio)",
            Formula: $"COUNT({fieldA}) / COUNT({fieldB})",
            Inputs: [fieldA, fieldB],
            Format: "number",
            Decimals: 4,
            Type: "decimal(38, 6)",
            SourceModel: null);
    }
}
