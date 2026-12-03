using BoxerSemanticModel.Data.MySql;
using BoxerSemanticModel.Query;
using Xunit;

namespace BoxerSemanticModel.Tests.Query;

public sealed class SqlCompilerTests
{
    // task 3.6: AND-only, OR-only, and mixed AND+OR nested filter trees compile with correct parenthesization
    [Fact]
    public void SingleCondition_CompilesToSimpleWhereClause()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters = [new FilterCondition("sales.region", "=", "South")],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("WHERE `sales`.`region` = @p0", compiled.Sql);
        Assert.Equal("South", compiled.Parameters["@p0"]);
    }

    [Fact]
    public void AndGroup_CombinesConditionsWithAnd()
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
                    new FilterCondition("sales.year", "=", 2026),
                ]),
            ],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("`sales`.`region` = @p0 AND `sales`.`year` = @p1", compiled.Sql);
    }

    [Fact]
    public void OrGroup_CombinesConditionsWithOr()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters =
            [
                new FilterGroup(FilterGroupOperator.Or,
                [
                    new FilterCondition("sales.region", "=", "South"),
                    new FilterCondition("sales.region", "=", "North"),
                ]),
            ],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("`sales`.`region` = @p0 OR `sales`.`region` = @p1", compiled.Sql);
    }

    // Mirrors the requirement doc's AND+OR example:
    // sales.region = 'South' AND (sales.year = 2025 OR sales.year = 2026)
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

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("`sales`.`region` = @p0 AND (`sales`.`year` = @p1 OR `sales`.`year` = @p2)", compiled.Sql);
    }

    // task 3.7. Wire contract: order_by.desc is a boolean — false = ASC, true = DESC.
    [Theory]
    [InlineData(false, "ASC")]
    [InlineData(true, "DESC")]
    public void OrderBy_MapsDescBooleanToSqlDirection(bool desc, string expectedDirection)
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            OrderBy = [new OrderByClause("sales.revenue", desc)],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains($"ORDER BY `sales`.`revenue` {expectedDirection}", compiled.Sql);
    }

    // Regression: "in"/"not_in" with an array value produced invalid SQL (a bare
    // "field IN @p0" with the whole array bound to one parameter) — fixed to expand
    // into a parenthesized, comma-separated parameter list.
    [Fact]
    public void InOperator_WithArrayValue_ExpandsToParenthesizedParameterList()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters = [new FilterCondition("sales.year", "in", new List<object?> { 2025L, 2026L })],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("`sales`.`year` IN (@p0, @p1)", compiled.Sql);
        Assert.Equal(2025L, compiled.Parameters["@p0"]);
        Assert.Equal(2026L, compiled.Parameters["@p1"]);
    }

    // Regression: a JSON string value ("1") filtering an integer column bound as a
    // text/varchar parameter, and PostgreSQL rejected `integer = text` outright
    // ("operator does not exist"). The value must be coerced to match the column's type.
    [Fact]
    public void StringValue_FilteringAnIntegerColumn_IsCoercedToLong()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters = [new FilterCondition("sales.year", "=", "2026")],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Equal(2026L, compiled.Parameters["@p0"]);
    }

    [Fact]
    public void StringValue_FilteringADecimalColumn_IsCoercedToDecimal()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters = [new FilterCondition("sales.revenue", ">", "1000.50")],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Equal(1000.50m, compiled.Parameters["@p0"]);
    }

    [Fact]
    public void StringValues_InAnInFilter_OnAnIntegerColumn_AreEachCoerced()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters = [new FilterCondition("sales.year", "in", new List<object?> { "2025", "2026" })],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Equal(2025L, compiled.Parameters["@p0"]);
        Assert.Equal(2026L, compiled.Parameters["@p1"]);
    }

    [Fact]
    public void StringValue_FilteringAStringColumn_IsLeftAsString()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters = [new FilterCondition("sales.region", "=", "South")],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Equal("South", compiled.Parameters["@p0"]);
    }

    [Fact]
    public void NotInOperator_WithArrayValue_ExpandsToParenthesizedParameterList()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters = [new FilterCondition("sales.region", "not_in", new List<object?> { "North", "East" })],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("`sales`.`region` NOT IN (@p0, @p1)", compiled.Sql);
    }

    [Fact]
    public void OrderBy_WithNoDirSpecified_DefaultsToAscending()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            OrderBy = [new OrderByClause("sales.revenue")],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("ORDER BY `sales`.`revenue` ASC", compiled.Sql);
    }

    // task 3.8: filter values never appear as literals in generated SQL text; only as parameters
    [Fact]
    public void FilterValue_WithSqlMetacharacters_IsNeverInlinedIntoSql()
    {
        var maliciousValue = "South'; DROP TABLE sales; --";
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Filters = [new FilterCondition("sales.region", "=", maliciousValue)],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.DoesNotContain(maliciousValue, compiled.Sql);
        Assert.Equal(maliciousValue, compiled.Parameters["@p0"]);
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

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.CalendarSchema());

        Assert.Contains("FROM `calendar` INNER JOIN `calendar_types` ON `calendar`.`calendar_type_id` = `calendar_types`.`calendar_type_id`", compiled.Sql);
    }

    [Fact]
    public void LimitAndOffset_AreAppliedInStarRocksSyntax()
    {
        var request = new QueryRequest { Model = "sales", Dimensions = ["sales.region"], Limit = 100, Offset = 0 };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("LIMIT 100", compiled.Sql);
        Assert.Contains("OFFSET 0", compiled.Sql);
    }

    // POST /api/v1/query "calculations": a single-input calc reuses its catalog aggregation.
    [Fact]
    public void SingleInputCalculation_CompilesToItsAggregation()
    {
        var request = new QueryRequest { Model = "sales", Calculations = ["sales.revenue_sum"] };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("SUM(`sales`.`revenue`) AS `sales.revenue_sum`", compiled.Sql);
        Assert.Contains("sales.revenue_sum", compiled.ResultColumns);
    }

    // The auto-generated two-input calculation: COUNT(a) / COUNT(b), cast so integer division doesn't truncate.
    [Fact]
    public void TwoInputCalculation_CompilesToACastCountRatio()
    {
        var request = new QueryRequest { Model = "sales", Calculations = ["sales.year_to_revenue_count_ratio"] };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains(
            "CAST(COUNT(`sales`.`year`) AS DECIMAL(38,6)) / NULLIF(COUNT(`sales`.`revenue`), 0) AS `sales.year_to_revenue_count_ratio`",
            compiled.Sql);
    }

    // A calculation alone (no measures) must still trigger GROUP BY when dimensions are present,
    // since it compiles to an aggregate expression mixed with non-aggregated dimension columns.
    [Fact]
    public void DimensionWithOnlyACalculation_StillGroupsByTheDimension()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Calculations = ["sales.revenue_sum"],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("GROUP BY `sales`.`region`", compiled.Sql);
    }

    // Regression: a plain `measures` entry previously auto-wrapped in its schema-suggested
    // aggregation (e.g. SUM). Aggregation must only come from an explicitly requested
    // `calculations` entry now — a measure is selected raw.
    [Fact]
    public void Measure_IsSelectedRaw_NoAutomaticAggregation()
    {
        var request = new QueryRequest { Model = "sales", Measures = ["sales.revenue"] };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("SELECT `sales`.`revenue` AS `sales.revenue`", compiled.Sql);
        Assert.DoesNotContain("SUM(", compiled.Sql);
    }

    [Fact]
    public void DimensionWithOnlyAMeasure_NoCalculations_DoesNotGroupBy()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Measures = ["sales.revenue"],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.DoesNotContain("GROUP BY", compiled.Sql);
    }

    // Regression: a raw `measures` column together with any `calculations` entry used to
    // compile to invalid SQL (an aggregate and a bare column with no GROUP BY at all, or a
    // GROUP BY that omitted the measure) — rejected by every real database with "column
    // must appear in the GROUP BY clause or be used in an aggregate function" (Postgres
    // 42803). The measure must be included in GROUP BY alongside any dimensions.
    [Fact]
    public void MeasureAndCalculation_TogetherSelectDistinctColumns_AndGroupByIncludesTheMeasure()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Measures = ["sales.revenue"],
            Calculations = ["sales.revenue_sum"],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("`sales`.`revenue` AS `sales.revenue`", compiled.Sql);
        Assert.Contains("SUM(`sales`.`revenue`) AS `sales.revenue_sum`", compiled.Sql);
        Assert.Contains("GROUP BY `sales`.`revenue`", compiled.Sql);
    }

    [Fact]
    public void DimensionMeasureAndCalculation_GroupByIncludesBothTheDimensionAndTheMeasure()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Measures = ["sales.revenue"],
            Calculations = ["sales.revenue_sum"],
        };

        var compiled = new MySqlQueryPreparer().Prepare(request, TestFixtures.SalesSchema());

        Assert.Contains("GROUP BY `sales`.`region`, `sales`.`revenue`", compiled.Sql);
    }
}
