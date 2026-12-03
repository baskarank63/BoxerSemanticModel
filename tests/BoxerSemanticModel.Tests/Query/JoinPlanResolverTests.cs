using BoxerSemanticModel.Query;
using Xunit;

namespace BoxerSemanticModel.Tests.Query;

public sealed class JoinPlanResolverTests
{
    [Fact]
    public void SingleTableQuery_ProducesNoJoinSteps()
    {
        var request = new QueryRequest { Model = "sales", Dimensions = ["sales.region"] };

        var plan = JoinPlanResolver.Resolve(request, TestFixtures.SalesSchema());

        Assert.Equal("sales", plan.BaseTable);
        Assert.Empty(plan.Steps);
    }

    [Fact]
    public void TwoRelatedTables_ProducesOneJoinStep()
    {
        var request = new QueryRequest
        {
            Model = "calendar",
            Dimensions = ["calendar.year_month", "calendar.calendar_date"],
            Measures = ["calendar_types.calendar_type_id"],
        };

        var plan = JoinPlanResolver.Resolve(request, TestFixtures.CalendarSchema());

        Assert.Equal("calendar", plan.BaseTable);
        var step = Assert.Single(plan.Steps);
        Assert.Equal("calendar_types", step.NewTable);
        Assert.Equal("calendar", step.ExistingTable);
        Assert.Equal("calendar_type_id", step.ExistingColumn);
        Assert.Equal("calendar_type_id", step.NewColumn);
    }

    [Fact]
    public void RelationshipDeclaredInReverseDirection_IsStillFollowed()
    {
        // Base table is calendar_types (first dimension), but the FK is declared calendar -> calendar_types.
        var request = new QueryRequest
        {
            Model = "calendar",
            Dimensions = ["calendar_types.name"],
            Measures = ["calendar.calendar_date"],
        };

        var plan = JoinPlanResolver.Resolve(request, TestFixtures.CalendarSchema());

        Assert.Equal("calendar_types", plan.BaseTable);
        var step = Assert.Single(plan.Steps);
        Assert.Equal("calendar", step.NewTable);
        Assert.Equal("calendar_types", step.ExistingTable);
    }

    [Fact]
    public void MultiHopChain_JoinsThroughIntermediateTable()
    {
        var request = new QueryRequest
        {
            Model = "chain",
            Dimensions = ["a.id"],
            Measures = ["c.name"],
        };

        var plan = JoinPlanResolver.Resolve(request, TestFixtures.ChainedSchema());

        Assert.Equal("a", plan.BaseTable);
        Assert.Equal(2, plan.Steps.Count);
        Assert.Equal("b", plan.Steps[0].NewTable);
        Assert.Equal("c", plan.Steps[1].NewTable);
        Assert.Equal("b", plan.Steps[1].ExistingTable);
    }

    [Fact]
    public void FieldsFromUnrelatedTables_ThrowsNoJoinPath()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Measures = ["calendar_types.calendar_type_id"],
        };

        var schema = TestFixtures.SalesSchema() with { Tables = [.. TestFixtures.SalesSchema().Tables, .. TestFixtures.CalendarSchema().Tables] };

        var ex = Assert.Throws<QueryValidationException>(() => JoinPlanResolver.Resolve(request, schema));
        Assert.Equal("no_join_path", ex.Code);
    }

    [Fact]
    public void FiltersReferencingAnotherTable_AreIncludedInJoinPlan()
    {
        var request = new QueryRequest
        {
            Model = "calendar",
            Dimensions = ["calendar.year_month"],
            Filters = [new FilterCondition("calendar_types.calendar_type_id", "=", 1)],
        };

        var plan = JoinPlanResolver.Resolve(request, TestFixtures.CalendarSchema());

        Assert.Equal("calendar", plan.BaseTable);
        var step = Assert.Single(plan.Steps);
        Assert.Equal("calendar_types", step.NewTable);
    }
}
