using System.Diagnostics;
using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Configuration;
using BoxerSemanticModel.Data;
using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;
using Microsoft.Extensions.Options;

namespace BoxerSemanticModel.Services;

public interface IQueryService
{
    /// <summary>
    /// Throws <see cref="ModelNotFoundException"/>, <see cref="QueryValidationException"/>,
    /// <see cref="DatabaseUnavailableException"/>, <see cref="QueryExecutionFailedException"/>,
    /// or <see cref="QueryTimeoutException"/>.
    /// </summary>
    Task<CacheAwareResult<QueryResponseDto>> ExecuteAsync(QueryRequest request, CancellationToken cancellationToken = default);
}

public sealed class QueryService(
    IDatabaseProviderResolver resolver,
    ICacheService cache,
    IOptions<QueryExecutionOptions> queryOptions) : IQueryService
{
    /// <summary>POST /api/v1/query: "limit ... default 1000, max 10000".</summary>
    private const int DefaultLimit = 1000;

    public async Task<CacheAwareResult<QueryResponseDto>> ExecuteAsync(QueryRequest request, CancellationToken cancellationToken = default)
    {
        var timings = new QueryTimingsAccumulator();

        if (string.IsNullOrWhiteSpace(request.Model))
        {
            throw QueryValidationException.MissingModel();
        }

        if (request.Limit is < 0)
        {
            throw QueryValidationException.InvalidPagination("limit");
        }

        if (request.Offset is < 0)
        {
            throw QueryValidationException.InvalidPagination("offset");
        }

        // POST /api/v1/query: "limit ... default 1000, max 10000" — normalize once, up
        // front, so validation/compilation/execution/caching all see the same effective value.
        var request0 = request.Limit is null ? request with { Limit = DefaultLimit } : request;

        // Filters only: bare "calendar_type_id" defaults to "calendar.calendar_type_id" —
        // rewritten up front so validation, compilation, and caching all see the qualified field.
        request0 = QueryValidator.NormalizeFilterFields(request0);

        var modelResolveSw = Stopwatch.StartNew();
        var provider = await resolver.ResolveAsync(request0.Model, cancellationToken); // throws ModelNotFoundException
        var schema = await provider.GetSchemaAsync(request0.Model, cancellationToken); // throws DatabaseUnavailableException
        modelResolveSw.Stop();
        timings.SetModelResolve(modelResolveSw.Elapsed.TotalMilliseconds);

        var expressionSw = Stopwatch.StartNew();
        QueryValidator.Validate(request0, schema);
        expressionSw.Stop();
        timings.SetExpressionBuild(expressionSw.Elapsed.TotalMilliseconds);

        var cacheLookupSw = Stopwatch.StartNew();
        var cacheKey = QueryCacheKeyBuilder.Build(request0, provider);
        var cached = await cache.TryGetAsync<QueryResponseDto>(CacheKeys.QueryResultPrefix + cacheKey, cancellationToken);
        cacheLookupSw.Stop();
        timings.SetCacheLookup(cacheLookupSw.Elapsed.TotalMilliseconds);

        if (cached is not null)
        {
            var hitResponse = cached with { Meta = cached.Meta with { ResultCacheHit = true }, Timings = timings.ToDto() };
            return new CacheAwareResult<QueryResponseDto>(hitResponse, FromCache: true, cacheKey);
        }

        var compileSw = Stopwatch.StartNew();
        var compiled = provider.Prepare(request0, schema);
        compileSw.Stop();
        timings.SetSqlCompile(compileSw.Elapsed.TotalMilliseconds);

        var executeSw = Stopwatch.StartNew();
        var result = await provider.ExecuteQueryAsync(compiled, TimeSpan.FromSeconds(queryOptions.Value.TimeoutSeconds), cancellationToken);
        executeSw.Stop();
        timings.SetDbExecute(executeSw.Elapsed.TotalMilliseconds);

        var serializeSw = Stopwatch.StartNew();
        var response = new QueryResponseDto(
            Model: request0.Model,
            Columns: result.Columns,
            Rows: result.Rows,
            RowCount: result.Rows.Count,
            Timings: timings.ToDto(),
            Meta: new QueryResponseMetaDto(
                Timestamp: DateTimeOffset.UtcNow.ToString("O"),
                ModelWasCached: false,
                ResultCacheHit: false,
                ResultCacheKey: cacheKey,
                ActiveRefs: JoinPlanResolver.CollectReferencedTables(request0, schema),
                Federated: false,
                FederationSourceModels: [],
                Warnings: [],
                Limit: request0.Limit,
                Offset: request0.Offset,
                HasMore: result.Rows.Count >= request0.Limit),
            Sql: compiled.Sql);
        serializeSw.Stop();
        timings.SetSerialize(serializeSw.Elapsed.TotalMilliseconds);

        var cacheStoreSw = Stopwatch.StartNew();
        await cache.SetAsync(CacheKeys.QueryResultPrefix + cacheKey, response, cancellationToken);
        cacheStoreSw.Stop();
        timings.SetCacheStore(cacheStoreSw.Elapsed.TotalMilliseconds);

        var finalResponse = response with { Timings = timings.ToDto() };
        return new CacheAwareResult<QueryResponseDto>(finalResponse, FromCache: false, cacheKey);
    }
}

public sealed class QueryExecutionOptions
{
    public const string SectionName = "Query";

    /// <summary>Configurable execution timeout (semantic-query-api: "Query execution respects a configurable timeout").</summary>
    public int TimeoutSeconds { get; set; } = 30;
}
