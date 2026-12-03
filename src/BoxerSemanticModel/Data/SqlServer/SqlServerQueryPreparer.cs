using System.Text;
using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;
using BoxerSemanticModel.Services;

namespace BoxerSemanticModel.Data.SqlServer;

/// <summary>
/// SQL Server query preparer — self-contained, not shared with PostgreSQL/MySQL. This is
/// the concrete case that ruled out a shared preparer base: SQL Server has no `LIMIT`
/// clause at all — pagination is `OFFSET n ROWS [FETCH NEXT m ROWS ONLY]`, and `OFFSET`
/// requires an `ORDER BY` to be present, which the other two dialects don't need.
/// </summary>
public sealed class SqlServerQueryPreparer : IQueryPreparer
{
    public CompiledQuery Prepare(QueryRequest request, ModelSchema schema)
    {
        var parameters = new Dictionary<string, object?>();
        var paramIndex = 0;

        string NextParam(object? value)
        {
            var name = $"@p{paramIndex++}";
            parameters[name] = value;
            return name;
        }

        var resultColumns = new List<string>();
        var selectParts = new List<string>();

        foreach (var dimension in request.Dimensions)
        {
            selectParts.Add($"{QuoteField(dimension)} AS {QuoteIdentifier(dimension)}");
            resultColumns.Add(dimension);
        }

        // `measures` are selected raw — no aggregation function. Aggregation only ever
        // comes from an explicitly requested `calculations` entry, whose own formula
        // (e.g. `SUM(sales.revenue)`, from GET /api/v1/models/{name}/schema) says exactly
        // which function to apply. A measure and its `_sum`/`_count` calculation can both
        // be requested side by side as distinct, independently-named result columns.
        foreach (var measure in request.Measures)
        {
            selectParts.Add($"{QuoteField(measure)} AS {QuoteIdentifier(measure)}");
            resultColumns.Add(measure);
        }

        if (request.Calculations.Count > 0)
        {
            var calculationCatalog = SchemaCatalogBuilder.Build(schema).Calculations.ToDictionary(c => c.Name, StringComparer.Ordinal);
            foreach (var calculationName in request.Calculations)
            {
                var calculation = calculationCatalog[calculationName]; // pre-validated by QueryValidator
                selectParts.Add($"{RenderCalculationExpression(calculation)} AS {QuoteIdentifier(calculationName)}");
                resultColumns.Add(calculationName);
            }
        }

        if (selectParts.Count == 0)
        {
            selectParts.Add("*");
        }

        var joinPlan = JoinPlanResolver.Resolve(request, schema);

        var sql = new StringBuilder();
        sql.Append("SELECT ").Append(string.Join(", ", selectParts));
        sql.Append(" FROM ").Append(QuoteIdentifier(joinPlan.BaseTable));
        AppendJoins(sql, joinPlan);

        if (request.Filters.Count > 0)
        {
            sql.Append(" WHERE ").Append(string.Join(" AND ", request.Filters.Select(f => RenderNode(f, schema, NextParam))));
        }

        // GROUP BY is only needed when an aggregate expression (a calculation) is in the
        // SELECT list. When it is, every non-aggregated column in the SELECT list —
        // dimensions AND raw measures alike — must appear in GROUP BY, or the database
        // rejects the query outright. Omitting measures here was the bug that made
        // `measures` + `calculations` together always fail, even with zero dimensions.
        if (request.Calculations.Count > 0 && (request.Dimensions.Count > 0 || request.Measures.Count > 0))
        {
            var groupByColumns = request.Dimensions.Concat(request.Measures);
            sql.Append(" GROUP BY ").Append(string.Join(", ", groupByColumns.Select(QuoteField)));
        }

        var needsPagination = request.Limit is not null || request.Offset is not null;

        if (request.OrderBy.Count > 0)
        {
            var orderParts = request.OrderBy.Select(o => $"{QuoteField(o.Field)} {(o.IsDescending ? "DESC" : "ASC")}");
            sql.Append(" ORDER BY ").Append(string.Join(", ", orderParts));
        }
        else if (needsPagination)
        {
            // OFFSET/FETCH requires an ORDER BY; without one from the request, order by
            // nothing meaningful — this only affects pagination stability, not correctness.
            sql.Append(" ORDER BY (SELECT NULL)");
        }

        // SQL Server pagination: OFFSET n ROWS [FETCH NEXT m ROWS ONLY] — no LIMIT keyword.
        if (needsPagination)
        {
            sql.Append(" OFFSET ").Append(request.Offset ?? 0).Append(" ROWS");
            if (request.Limit is int limit)
            {
                sql.Append(" FETCH NEXT ").Append(limit).Append(" ROWS ONLY");
            }
        }

        return new CompiledQuery(sql.ToString(), parameters, resultColumns);
    }

    /// <summary>
    /// Renders a catalog calculation's known formula shapes: a single-input aggregation
    /// (decision 20, e.g. `SUM(sales.revenue)`) or a two-input count ratio, cast to `float`
    /// so SQL Server's integer `/` doesn't truncate.
    /// </summary>
    private static string RenderCalculationExpression(CatalogCalculationDto calculation) => calculation.Inputs.Count switch
    {
        2 => $"CAST(COUNT({QuoteField(calculation.Inputs[0])}) AS float) / NULLIF(COUNT({QuoteField(calculation.Inputs[1])}), 0)",
        _ => $"{calculation.Formula[..calculation.Formula.IndexOf('(')]}({QuoteField(calculation.Inputs[0])})",
    };

    private static void AppendJoins(StringBuilder sql, JoinPlanResolver.JoinPlan joinPlan)
    {
        foreach (var step in joinPlan.Steps)
        {
            sql.Append(" INNER JOIN ").Append(QuoteIdentifier(step.NewTable))
               .Append(" ON ").Append(QuoteIdentifier(step.ExistingTable)).Append('.').Append(QuoteIdentifier(step.ExistingColumn))
               .Append(" = ").Append(QuoteIdentifier(step.NewTable)).Append('.').Append(QuoteIdentifier(step.NewColumn));
        }
    }

    private static string RenderNode(FilterNode node, ModelSchema schema, Func<object?, string> nextParam) => node switch
    {
        FilterCondition c => RenderCondition(c, schema, nextParam),
        FilterGroup g => RenderGroup(g, schema, nextParam),
        _ => throw new InvalidOperationException("Unknown filter node type."),
    };

    private static string RenderGroup(FilterGroup group, ModelSchema schema, Func<object?, string> nextParam)
    {
        var op = group.Operator == FilterGroupOperator.Or ? " OR " : " AND ";
        return $"({string.Join(op, group.Conditions.Select(c => RenderNode(c, schema, nextParam)))})";
    }

    /// <summary>
    /// `IN`/`NOT IN` require a parenthesized, comma-separated parameter list — a bare
    /// `field IN @p0` is invalid SQL, and binding the whole array as a single parameter
    /// doesn't work portably either. A scalar value sent with `in`/`not_in` is still
    /// wrapped in a single-element list so the parenthesized form is always emitted.
    /// Every bound value is coerced to the target column's actual type first (e.g. a
    /// JSON string `"1"` filtering an integer column becomes the `long` 1) — SQL Server's
    /// implicit-conversion rules for comparisons are narrower than they look and this
    /// keeps behavior consistent with the other two dialects regardless.
    /// </summary>
    private static string RenderCondition(FilterCondition condition, ModelSchema schema, Func<object?, string> nextParam)
    {
        var sqlOp = FilterOperators.SqlByOperator[condition.Op];

        if (condition.Op is "in" or "not_in")
        {
            var values = condition.Value is System.Collections.IEnumerable list and not string
                ? list.Cast<object?>()
                : Enumerable.Repeat(condition.Value, 1);
            var coerced = values.Select(v => FilterValueCoercion.Coerce(v, condition.Field, schema));
            return $"{QuoteField(condition.Field)} {sqlOp} ({string.Join(", ", coerced.Select(nextParam))})";
        }

        var coercedValue = FilterValueCoercion.Coerce(condition.Value, condition.Field, schema);
        return $"{QuoteField(condition.Field)} {sqlOp} {nextParam(coercedValue)}";
    }

    /// <summary>Renders a dotted "table.column" field as `[table].[column]`.</summary>
    private static string QuoteField(string dottedField)
    {
        var parts = dottedField.Split('.', 2);
        return parts.Length == 2
            ? $"{QuoteIdentifier(parts[0])}.{QuoteIdentifier(parts[1])}"
            : QuoteIdentifier(dottedField);
    }

    private static string QuoteIdentifier(string identifier) => $"[{identifier.Replace("]", "]]")}]";
}
