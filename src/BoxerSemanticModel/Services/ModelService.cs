using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Data;
using BoxerSemanticModel.Models;

namespace BoxerSemanticModel.Services;

public interface IModelService
{
    Task<CacheAwareResult<ModelListResponse>> ListModelsAsync(CancellationToken cancellationToken = default);
}

public sealed class ModelService(IDatabaseProviderResolver resolver, ICacheService cache) : IModelService
{
    public async Task<CacheAwareResult<ModelListResponse>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var key = CacheKeys.ModelsList();
        var cached = await cache.TryGetAsync<ModelListResponse>(key, cancellationToken);
        if (cached is not null)
        {
            return new CacheAwareResult<ModelListResponse>(cached, FromCache: true, key);
        }

        var response = new ModelListResponse(await resolver.ListModelsAsync(cancellationToken));
        await cache.SetAsync(key, response, cancellationToken);
        return new CacheAwareResult<ModelListResponse>(response, FromCache: false, key);
    }
}
