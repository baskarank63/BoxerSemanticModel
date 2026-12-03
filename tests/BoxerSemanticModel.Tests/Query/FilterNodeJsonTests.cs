using System.Text.Json;
using BoxerSemanticModel.Query;
using Xunit;

namespace BoxerSemanticModel.Tests.Query;

public sealed class FilterNodeJsonTests
{
    [Fact]
    public void QueryRequest_DeserializesNestedAndOrFilterTree()
    {
        var json = """
        {
          "model": "sales",
          "dimensions": ["sales.region"],
          "filters": [
            {
              "operator": "AND",
              "conditions": [
                { "field": "sales.region", "op": "=", "value": "South" },
                {
                  "operator": "OR",
                  "conditions": [
                    { "field": "sales.year", "op": "=", "value": 2025 },
                    { "field": "sales.year", "op": "=", "value": 2026 }
                  ]
                }
              ]
            }
          ]
        }
        """;

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var request = JsonSerializer.Deserialize<QueryRequest>(json, options)!;

        var topGroup = Assert.IsType<FilterGroup>(request.Filters[0]);
        Assert.Equal(FilterGroupOperator.And, topGroup.Operator);
        Assert.Equal(2, topGroup.Conditions.Count);

        var nestedOr = Assert.IsType<FilterGroup>(topGroup.Conditions[1]);
        Assert.Equal(FilterGroupOperator.Or, nestedOr.Operator);
        Assert.Equal(2, nestedOr.Conditions.Count);
    }

    // Without explicit JsonPropertyName attributes, ASP.NET Core's default camelCase policy
    // (JsonSerializerDefaults.Web, used by controller model binding) leaves `order_by`
    // unbound — case-insensitive matching bridges casing, not underscores.
    [Fact]
    public void QueryRequest_DeserializesSnakeCaseFields_UnderAspNetCoreDefaultJsonOptions()
    {
        var json = """
        {
          "model": "sales",
          "dimensions": ["sales.region"],
          "measures": ["sales.revenue"],
          "calculations": ["sales.revenue_sum"],
          "order_by": [ { "field": "sales.revenue", "desc": true } ],
          "limit": 100,
          "offset": 10,
          "anchor_date": "2026-10-09"
        }
        """;

        var request = JsonSerializer.Deserialize<QueryRequest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(new DateTime(2026, 10, 9), request.AnchorDate);
        Assert.Null(JsonSerializer.Deserialize<QueryRequest>("""{ "model": "m", "anchor_date": null }""")!.AnchorDate);
        Assert.Equal(["sales.revenue_sum"], request.Calculations);
        Assert.Equal("sales.revenue", request.OrderBy[0].Field);
        Assert.True(request.OrderBy[0].IsDescending);
        Assert.Equal(100, request.Limit);
        Assert.Equal(10, request.Offset);
    }

    // Regression: an array filter value (for "in"/"not_in") previously fell through to
    // GetRawText() and was read as the literal string "[0,1]", not a list of values.
    [Fact]
    public void FilterCondition_ArrayValue_ParsesAsAListOfValues_NotRawText()
    {
        var json = """{ "field": "sales.year", "op": "in", "value": [2025, 2026] }""";

        var node = JsonSerializer.Deserialize<FilterNode>(json)!;

        var condition = Assert.IsType<FilterCondition>(node);
        var values = Assert.IsAssignableFrom<List<object?>>(condition.Value);
        Assert.Equal([2025L, 2026L], values);
    }
}
