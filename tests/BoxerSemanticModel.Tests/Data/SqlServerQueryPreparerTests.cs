using BoxerSemanticModel.Data.SqlServer;
using BoxerSemanticModel.Query;
using Xunit;

namespace BoxerSemanticModel.Tests.Data;

public sealed class SqlServerQueryPreparerTests
{
    [Fact]
    public void UsesBracketIdentifiers()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters = [new FilterCondition("sales.region", "=", "South")],
        };

        var compiled = new SqlServerQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("[sales].[region]", compiled.Sql);
        Assert.DoesNotContain("`", compiled.Sql);
        Assert.DoesNotContain("\"", compiled.Sql);
    }

    // The case that ruled out a shared preparer base: no LIMIT keyword at all.
    [Fact]
    public void Pagination_UsesOffsetFetchNext_NotLimit()
    {
        var request = new QueryRequest { Model = "sales", Dimensions = ["sales.region"], Limit = 100, Offset = 20 };

        var compiled = new SqlServerQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.DoesNotContain("LIMIT", compiled.Sql);
        Assert.Contains("OFFSET 20 ROWS FETCH NEXT 100 ROWS ONLY", compiled.Sql);
    }

    [Fact]
    public void Pagination_WithoutExplicitOrderBy_AddsANoOpOrderBy()
    {
        // OFFSET requires an ORDER BY in SQL Server; if the request didn't specify one,
        // a no-op ORDER BY must be synthesized so the query is even valid.
        var request = new QueryRequest { Model = "sales", Dimensions = ["sales.region"], Limit = 10 };

        var compiled = new SqlServerQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("ORDER BY (SELECT NULL) OFFSET 0 ROWS FETCH NEXT 10 ROWS ONLY", compiled.Sql);
    }

    [Fact]
    public void NoPagination_OmitsOffsetEntirely()
    {
        var request = new QueryRequest { Model = "sales", Dimensions = ["sales.region"] };

        var compiled = new SqlServerQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.DoesNotContain("OFFSET", compiled.Sql);
    }

    // The reported bug: dimensions/measures spanning two FK-related tables must produce a JOIN,
    // not a single-table FROM with an unbound cross-table identifier.
    [Fact]
    public void FieldsFromRelatedTables_ProduceInnerJoin()
    {
        var request = new QueryRequest
        {
            Model = "calendar",
            Dimensions = ["calendar.year_month", "calendar.calendar_date"],
            Measures = ["calendar_types.calendar_type_id"],
            Filters = [new FilterCondition("calendar.calendar_type_id", "=", 1)],
        };

        var compiled = new SqlServerQueryPreparer().Prepare(request, TestFixtures.CalendarSchema());

        Assert.Contains("FROM [calendar] INNER JOIN [calendar_types] ON [calendar].[calendar_type_id] = [calendar_types].[calendar_type_id]", compiled.Sql);
    }

    [Fact]
    public void NestedAndOr_PreservesGroupingWithParentheses()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters =
            [
                new FilterGroup(FilterGroupOperator.And,
                [
                    new FilterCondition("sales.region", "=", "South"),
                    new FilterGroup(FilterGroupOperator.Or,
                    [
                        new FilterCondition("sales.year", "=", 2025),
                        new FilterCondition("sales.year", "=", 2026),
                    ]),
                ]),
            ],
        };

        var compiled = new SqlServerQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("[sales].[region] = @p0 AND ([sales].[year] = @p1 OR [sales].[year] = @p2)", compiled.Sql);
    }

    // Two-input count-ratio calculation, cast to `float` so SQL Server's integer `/` doesn't truncate.
    [Fact]
    public void TwoInputCalculation_CompilesToACastCountRatio()
    {
        var request = new QueryRequest { Model = "sales", Calculations = ["sales.year_to_revenue_count_ratio"] };

        var compiled = new SqlServerQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains(
            "CAST(COUNT([sales].[year]) AS float) / NULLIF(COUNT([sales].[revenue]), 0) AS [sales.year_to_revenue_count_ratio]",
            compiled.Sql);
    }
}
