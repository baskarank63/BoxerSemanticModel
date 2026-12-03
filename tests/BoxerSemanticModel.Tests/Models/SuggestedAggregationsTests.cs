using BoxerSemanticModel.Models;
using Xunit;

namespace BoxerSemanticModel.Tests.Models;

public sealed class SuggestedAggregationsTests
{
    // tasks 5.4 / semantic-schema-api: suggested_aggregations by data type
    [Fact]
    public void StringColumn_SuggestsCount()
    {
        var column = new ColumnInfo("region", ColumnDataType.String);
        Assert.Equal(["COUNT"], column.SuggestedAggregations);
    }

    [Fact]
    public void IntegerColumn_SuggestsSumThenCount()
    {
        var column = new ColumnInfo("year", ColumnDataType.Integer);
        Assert.Equal(["SUM", "COUNT"], column.SuggestedAggregations);
    }

    [Fact]
    public void DecimalColumn_SuggestsSum()
    {
        var column = new ColumnInfo("revenue", ColumnDataType.Decimal);
        Assert.Equal(["SUM"], column.SuggestedAggregations);
    }
}
