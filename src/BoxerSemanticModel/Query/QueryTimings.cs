using System.Diagnostics;
using System.Text.Json.Serialization;

namespace BoxerSemanticModel.Query;

/// <summary>Per-stage timings (semantic-query-api: "Query execution captures stage timings").</summary>
public sealed class QueryTimingsAccumulator
{
    public double RefInferenceMs { get; private set; }
    public double CacheLookupMs { get; private set; }
    public double ModelResolveMs { get; private set; }
    public double ExpressionBuildMs { get; private set; }
    public double SqlCompileMs { get; private set; }
    public double DbExecuteMs { get; private set; }
    public double SerializeMs { get; private set; }
    public double CacheStoreMs { get; private set; }

    private readonly Stopwatch _total = Stopwatch.StartNew();

    public IDisposable Measure(Action<double> assign)
    {
        var sw = Stopwatch.StartNew();
        return new StageScope(() =>
        {
            sw.Stop();
            assign(sw.Elapsed.TotalMilliseconds);
        });
    }

    public async Task<T> MeasureAsync<T>(Func<Task<T>> action, Action<double> assign)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            return await action();
        }
        finally
        {
            sw.Stop();
            assign(sw.Elapsed.TotalMilliseconds);
        }
    }

    public void SetRefInference(double ms) => RefInferenceMs = ms;
    public void SetCacheLookup(double ms) => CacheLookupMs = ms;
    public void SetModelResolve(double ms) => ModelResolveMs = ms;
    public void SetExpressionBuild(double ms) => ExpressionBuildMs = ms;
    public void SetSqlCompile(double ms) => SqlCompileMs = ms;
    public void SetDbExecute(double ms) => DbExecuteMs = ms;
    public void SetSerialize(double ms) => SerializeMs = ms;
    public void SetCacheStore(double ms) => CacheStoreMs = ms;

    public QueryTimings ToDto() => new(
        RefInferenceMs, CacheLookupMs, ModelResolveMs, ExpressionBuildMs,
        SqlCompileMs, DbExecuteMs, SerializeMs, CacheStoreMs,
        _total.Elapsed.TotalMilliseconds);

    private sealed class StageScope(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }
}

public sealed record QueryTimings(
    [property: JsonPropertyName("ref_inference_ms")] double RefInferenceMs,
    [property: JsonPropertyName("cache_lookup_ms")] double CacheLookupMs,
    [property: JsonPropertyName("model_resolve_ms")] double ModelResolveMs,
    [property: JsonPropertyName("expression_build_ms")] double ExpressionBuildMs,
    [property: JsonPropertyName("sql_compile_ms")] double SqlCompileMs,
    [property: JsonPropertyName("db_execute_ms")] double DbExecuteMs,
    [property: JsonPropertyName("serialize_ms")] double SerializeMs,
    [property: JsonPropertyName("cache_store_ms")] double CacheStoreMs,
    [property: JsonPropertyName("total_ms")] double TotalMs);
