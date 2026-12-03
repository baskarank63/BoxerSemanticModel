namespace BoxerSemanticModel.Query;

/// <summary>
/// Computes a "Did you mean 'x'?" suggestion for an unknown field/measure/calculation name,
/// by plain Levenshtein edit distance against the resolved model's real names of the same
/// kind (api-error-handling spec, design decision 3). Suggests only when the closest
/// candidate is within `max(2, floor(len(input) * 0.4))` edits — proportionally more
/// tolerance for longer names, capped so a wildly wrong short name suggests nothing rather
/// than a misleading nearest match.
/// </summary>
public static class DidYouMeanSuggester
{
    public static string? Suggest(string input, IEnumerable<string> candidates)
    {
        string? best = null;
        var bestDistance = int.MaxValue;

        foreach (var candidate in candidates)
        {
            var distance = LevenshteinDistance(input, candidate);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        var threshold = Math.Max(2, input.Length * 4 / 10);
        return best is not null && bestDistance <= threshold ? best : null;
    }

    private static int LevenshteinDistance(string a, string b)
    {
        var rows = a.Length + 1;
        var cols = b.Length + 1;
        var distances = new int[rows, cols];

        for (var i = 0; i < rows; i++) distances[i, 0] = i;
        for (var j = 0; j < cols; j++) distances[0, j] = j;

        for (var i = 1; i < rows; i++)
        {
            for (var j = 1; j < cols; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                distances[i, j] = Math.Min(
                    Math.Min(distances[i - 1, j] + 1, distances[i, j - 1] + 1),
                    distances[i - 1, j - 1] + cost);
            }
        }

        return distances[rows - 1, cols - 1];
    }
}
