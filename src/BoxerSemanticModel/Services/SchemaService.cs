using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Data;
using BoxerSemanticModel.Models;

namespace BoxerSemanticModel.Services;

public interface ISchemaService
{
    /// <summary>Throws <see cref="ModelNotFoundException"/> or <see cref="DatabaseUnavailableException"/>.</summary>
    Task<CacheAwareResult<SchemaResponseDto>> GetSchemaAsync(string modelName, CancellationToken cancellationToken = default);
}

public sealed class SchemaService(IDatabaseProviderResolver resolver, ICacheService cache) : ISchemaService
{
    public async Task<CacheAwareResult<SchemaResponseDto>> GetSchemaAsync(string modelName, CancellationToken cancellationToken = default)
    {
        var key = CacheKeys.Schema(modelName);
        var cached = await cache.TryGetAsync<SchemaResponseDto>(key, cancellationToken);
        if (cached is not null)
        {
            return new CacheAwareResult<SchemaResponseDto>(cached, FromCache: true, key);
        }

        var provider = await resolver.ResolveAsync(modelName, cancellationToken); // throws ModelNotFoundException if no server has this database
        var schema = await provider.GetSchemaAsync(modelName, cancellationToken); // throws DatabaseUnavailableException

        // `source_model` (cross-model federation) has no configuration source yet —
        // SchemaCatalogBuilder leaves it null rather than guessing; wiring per-model
        // config for it is follow-up work, not something derivable from raw column
        // introspection.
        var dto = SchemaCatalogBuilder.Build(schema);

        await cache.SetAsync(key, dto, cancellationToken);
        return new CacheAwareResult<SchemaResponseDto>(dto, FromCache: false, key);
    }
}
