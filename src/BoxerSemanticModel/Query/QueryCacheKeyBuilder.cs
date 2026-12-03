using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BoxerSemanticModel.Data;

namespace BoxerSemanticModel.Query;

/// <summary>
/// Query-result cache key formula (design decision 19):
/// hash(connection_type, connection_identity, canonical_json(query_payload)).
/// `connection_identity` is a non-reversible fingerprint — never the raw connection
/// string — so this key is safe to log and to return in the response
/// (`result_cache_key`) without leaking credentials.
/// </summary>
public static class QueryCacheKeyBuilder
{
    private static readonly JsonSerializerOptions CanonicalOptions = new()
    {
        WriteIndented = false,
    };

    public static string Build(QueryRequest request, IDatabaseProvider provider)
    {
        var canonicalPayload = JsonSerializer.Serialize(new
        {
            model = request.Model,
            dimensions = request.Dimensions.OrderBy(x => x, StringComparer.Ordinal),
            measures = request.Measures.OrderBy(x => x, StringComparer.Ordinal),
            calculations = request.Calculations.OrderBy(x => x, StringComparer.Ordinal),
            filters = request.Filters,
            order_by = request.OrderBy,
            limit = request.Limit,
            offset = request.Offset,
            anchor_date = request.AnchorDate,
        }, CanonicalOptions);

        var raw = $"{provider.ConnectionType}|{provider.ConnectionIdentity}|{canonicalPayload}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
