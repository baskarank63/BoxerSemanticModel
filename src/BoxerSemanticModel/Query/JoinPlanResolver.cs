using BoxerSemanticModel.Models;
using BoxerSemanticModel.Services;

namespace BoxerSemanticModel.Query;

/// <summary>
/// Resolves which tables a query touches and, when it spans more than one, how to connect them
/// via the schema's discovered <see cref="RelationshipInfo"/> foreign keys. Dialect-agnostic —
/// each preparer renders the plan with its own identifier quoting, mirroring how
/// <see cref="FilterOperators"/> is shared while quoting stays per-dialect.
/// </summary>
public static class JoinPlanResolver
{
    /// <summary>One INNER JOIN hop: join <see cref="NewTable"/> onto a table already in the plan.</summary>
    public sealed record JoinStep(string NewTable, string ExistingTable, string ExistingColumn, string NewColumn);

    public sealed record JoinPlan(string BaseTable, IReadOnlyList<JoinStep> Steps);

    /// <summary>
    /// Distinct table prefixes referenced by dimensions, measures, calculations (via their
    /// resolved input fields), filters (recursively), and order-by, in encounter order.
    /// </summary>
    public static IReadOnlyList<string> CollectReferencedTables(QueryRequest request, ModelSchema schema)
    {
        var tables = new List<string>();

        void Add(string dottedField)
        {
            var table = dottedField.Split('.', 2).FirstOrDefault();
            if (table is not null && !tables.Contains(table, StringComparer.OrdinalIgnoreCase))
            {
                tables.Add(table);
            }
        }

        void Walk(FilterNode node)
        {
            switch (node)
            {
                case FilterCondition c:
                    Add(c.Field);
                    break;
                case FilterGroup g:
                    foreach (var child in g.Conditions)
                    {
                        Walk(child);
                    }

                    break;
            }
        }

        foreach (var dimension in request.Dimensions)
        {
            Add(dimension);
        }

        foreach (var measure in request.Measures)
        {
            Add(measure);
        }

        if (request.Calculations.Count > 0)
        {
            var calculationsByName = SchemaCatalogBuilder.Build(schema).Calculations.ToDictionary(c => c.Name, StringComparer.Ordinal);
            foreach (var calculation in request.Calculations)
            {
                if (calculationsByName.TryGetValue(calculation, out var resolved))
                {
                    foreach (var input in resolved.Inputs)
                    {
                        Add(input);
                    }
                }
            }
        }

        foreach (var filter in request.Filters)
        {
            Walk(filter);
        }

        foreach (var orderBy in request.OrderBy)
        {
            Add(orderBy.Field);
        }

        return tables;
    }

    /// <summary>
    /// Picks a base table (the first dimension/measure's table, matching the historical
    /// single-table behavior) and BFS's over the schema's relationships to join in every other
    /// referenced table. Throws <see cref="QueryValidationException"/> (NO_JOIN_PATH) if some
    /// referenced table can't be reached from the base table via any chain of relationships.
    /// </summary>
    public static JoinPlan Resolve(QueryRequest request, ModelSchema schema)
    {
        var referencedTables = CollectReferencedTables(request, schema);
        var baseTable = referencedTables.FirstOrDefault()
            ?? schema.Tables.FirstOrDefault()?.Name
            ?? request.Model;

        var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { baseTable };
        var steps = new List<JoinStep>();

        foreach (var target in referencedTables)
        {
            if (included.Contains(target))
            {
                continue;
            }

            var path = FindPath(included, target, schema.Relationships);
            if (path is null)
            {
                throw QueryValidationException.NoJoinPath(baseTable, target);
            }

            foreach (var step in path)
            {
                steps.Add(step);
                included.Add(step.NewTable);
            }
        }

        return new JoinPlan(baseTable, steps);
    }

    /// <summary>BFS from any table already in <paramref name="included"/> to <paramref name="target"/>, treating each relationship as an undirected edge.</summary>
    private static List<JoinStep>? FindPath(HashSet<string> included, string target, IReadOnlyList<RelationshipInfo> relationships)
    {
        var cameFrom = new Dictionary<string, JoinStep>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(included, StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>(included);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            foreach (var rel in relationships)
            {
                string? next = null;
                JoinStep? step = null;

                if (string.Equals(rel.FromTable, current, StringComparison.OrdinalIgnoreCase) && !visited.Contains(rel.ToTable))
                {
                    next = rel.ToTable;
                    step = new JoinStep(rel.ToTable, rel.FromTable, rel.FromColumn, rel.ToColumn);
                }
                else if (string.Equals(rel.ToTable, current, StringComparison.OrdinalIgnoreCase) && !visited.Contains(rel.FromTable))
                {
                    next = rel.FromTable;
                    step = new JoinStep(rel.FromTable, rel.ToTable, rel.ToColumn, rel.FromColumn);
                }

                if (next is null || step is null)
                {
                    continue;
                }

                visited.Add(next);
                cameFrom[next] = step;

                if (string.Equals(next, target, StringComparison.OrdinalIgnoreCase))
                {
                    return BuildPath(next, cameFrom);
                }

                queue.Enqueue(next);
            }
        }

        return null;
    }

    private static List<JoinStep> BuildPath(string target, Dictionary<string, JoinStep> cameFrom)
    {
        var path = new List<JoinStep>();
        var current = target;
        while (cameFrom.TryGetValue(current, out var step))
        {
            path.Add(step);
            current = step.ExistingTable;
        }

        path.Reverse();
        return path;
    }
}
