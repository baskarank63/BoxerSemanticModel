using BoxerSemanticModel.Models;
using BoxerSemanticModel.Services;

namespace BoxerSemanticModel.Query;

/// <summary>
/// Validates a QueryRequest against a resolved model schema before compilation
/// (semantic-query-api: "Query request validation rejects invalid fields, operators, dimensions, and measures").
/// </summary>
public static class QueryValidator
{
    /// <summary>Contract max for `limit` (POST /api/v1/query: "default 1000, max 10000").</summary>
    public const int MaxLimit = 10000;

    /// <summary>
    /// Filters only: a bare "calendar_type_id" field defaults to the "calendar" table (i.e.
    /// is treated as "calendar.calendar_type_id") before validation/compilation, so both the
    /// bare and fully-qualified forms are accepted. Dimensions, measures, and orderBy still
    /// require the fully-qualified "table.column" form — this rewrite only walks filters.
    /// </summary>
    public static QueryRequest NormalizeFilterFields(QueryRequest request)
    {
        if (request.Filters.Count == 0)
        {
            return request;
        }

        return request with { Filters = request.Filters.Select(NormalizeFilterNode).ToList() };
    }

    private static FilterNode NormalizeFilterNode(FilterNode node) => node switch
    {
        FilterCondition { Field: "calendar_type_id" } condition => condition with { Field = "calendar.calendar_type_id" },
        FilterGroup group => group with { Conditions = group.Conditions.Select(NormalizeFilterNode).ToList() },
        _ => node,
    };

    public static void Validate(QueryRequest request, ModelSchema schema)
    {
        // Computed once and threaded through every "unknown X" exception below as the
        // "Did you mean?" candidate pool (api-error-handling spec, design decision 3) —
        // dimensions+measures for a field lookup, calculation names for a calculation
        // lookup, never a merged pool.
        var catalog = SchemaCatalogBuilder.Build(schema);
        var knownFieldNames = catalog.Dimensions.Select(d => d.Name)
            .Concat(catalog.Measures.Select(m => m.Name))
            .ToList();
        var knownCalculationNames = catalog.Calculations.Select(c => c.Name).ToList();

        foreach (var dimension in request.Dimensions)
        {
            if (!schema.HasField(dimension))
            {
                throw QueryValidationException.UnknownDimension(dimension, knownFieldNames);
            }
        }

        foreach (var measure in request.Measures)
        {
            if (!schema.HasField(measure))
            {
                throw QueryValidationException.UnknownMeasure(measure, knownFieldNames);
            }
        }

        if (request.Calculations.Count > 0)
        {
            var knownCalculationSet = knownCalculationNames.ToHashSet(StringComparer.Ordinal);

            foreach (var calculation in request.Calculations)
            {
                if (!knownCalculationSet.Contains(calculation))
                {
                    throw QueryValidationException.UnknownCalculation(calculation, knownCalculationNames);
                }
            }
        }

        foreach (var filter in request.Filters)
        {
            ValidateFilterNode(filter, schema, knownFieldNames);
        }

        foreach (var orderBy in request.OrderBy)
        {
            if (!schema.HasField(orderBy.Field))
            {
                throw QueryValidationException.UnknownFilterField(orderBy.Field, knownFieldNames);
            }
        }

        if (request.Limit is < 0)
        {
            throw QueryValidationException.InvalidPagination("limit");
        }

        if (request.Limit > MaxLimit)
        {
            throw QueryValidationException.InvalidPagination("limit");
        }

        if (request.Offset is < 0)
        {
            throw QueryValidationException.InvalidPagination("offset");
        }

        // Fail fast when the requested fields span tables with no discoverable relationship,
        // rather than letting the compiler emit SQL the database will reject.
        JoinPlanResolver.Resolve(request, schema);
    }

    private static void ValidateFilterNode(FilterNode node, ModelSchema schema, IReadOnlyList<string> knownFieldNames)
    {
        switch (node)
        {
            case FilterCondition condition:
                if (!schema.HasField(condition.Field))
                {
                    throw QueryValidationException.UnknownFilterField(condition.Field, knownFieldNames);
                }

                if (!FilterOperators.IsSupported(condition.Op))
                {
                    throw QueryValidationException.UnsupportedOperator(condition.Field, condition.Op);
                }

                break;

            case FilterGroup group:
                if (group.Conditions.Count == 0)
                {
                    throw QueryValidationException.InvalidFilterGroup();
                }

                foreach (var child in group.Conditions)
                {
                    ValidateFilterNode(child, schema, knownFieldNames);
                }

                break;
        }
    }
}
