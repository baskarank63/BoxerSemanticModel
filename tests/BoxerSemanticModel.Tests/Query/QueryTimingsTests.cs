using BoxerSemanticModel.Query;
using Xunit;

namespace BoxerSemanticModel.Tests.Query;

public sealed class QueryTimingsTests
{
    // task 4.3
    [Fact]
    public void AllStages_AreNonNegativeAfterBeingSet()
    {
        var accumulator = new QueryTimingsAccumulator();
        accumulator.SetRefInference(1.0);
        accumulator.SetCacheLookup(0.5);
        accumulator.SetModelResolve(2.0);
        accumulator.SetExpressionBuild(0.3);
        accumulator.SetSqlCompile(1.1);
        accumulator.SetDbExecute(15.0);
        accumulator.SetSerialize(0.4);
        accumulator.SetCacheStore(0.2);

        var dto = accumulator.ToDto();

        Assert.True(dto.RefInferenceMs >= 0);
        Assert.True(dto.CacheLookupMs >= 0);
        Assert.True(dto.ModelResolveMs >= 0);
        Assert.True(dto.ExpressionBuildMs >= 0);
        Assert.True(dto.SqlCompileMs >= 0);
        Assert.True(dto.DbExecuteMs >= 0);
        Assert.True(dto.SerializeMs >= 0);
        Assert.True(dto.CacheStoreMs >= 0);
        Assert.True(dto.TotalMs >= 0);
    }
}
