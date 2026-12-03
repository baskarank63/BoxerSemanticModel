using BoxerSemanticModel.Query;
using Xunit;

namespace BoxerSemanticModel.Tests.Query;

public sealed class QueryValidatorTests
{
    // task 3.9
    [Fact]
    public void InvalidOperator_IsRejected()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Filters = [new FilterCondition("sales.region", "INVALID_OP", "South")],
        };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Equal("invalid_filter_operator", ex.Code);
    }

    [Fact]
    public void UnknownDimension_IsRejected()
    {
        var request = new QueryRequest { Model = "sales", Dimensions = ["sales.not_a_real_column"] };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Equal("unknown_dimension", ex.Code);
    }

    [Fact]
    public void UnknownMeasure_IsRejected()
    {
        var request = new QueryRequest { Model = "sales", Measures = ["sales.not_a_real_measure"] };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Equal("unknown_measure", ex.Code);
    }

    // api-error-handling spec: "Did-you-mean suggestions on unknown-field errors"
    [Fact]
    public void UnknownMeasure_WithACloseTypo_SuggestsTheRealMeasureName()
    {
        var request = new QueryRequest { Model = "sales", Measures = ["sales.revenu"] };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));

        Assert.Contains("Did you mean 'sales.revenue'?", ex.Message);
    }

    [Fact]
    public void UnknownMeasure_WithNoCloseMatch_HasNoSuggestion()
    {
        var request = new QueryRequest { Model = "sales", Measures = ["sales.completely_unrelated_xyz"] };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));

        Assert.DoesNotContain("Did you mean", ex.Message);
    }

    [Fact]
    public void UnknownFilterField_IsRejected()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Filters = [new FilterCondition("sales.unknown", "=", "x")],
        };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Equal("unknown_field", ex.Code);
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(null, -1)]
    public void NegativePagination_IsRejected(int? limit, int? offset)
    {
        var request = new QueryRequest { Model = "sales", Limit = limit, Offset = offset };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Equal("bad_request", ex.Code);
    }

    // POST /api/v1/query: "limit ... default 1000, max 10000"
    [Fact]
    public void LimitAboveMax_IsRejected()
    {
        var request = new QueryRequest { Model = "sales", Limit = QueryValidator.MaxLimit + 1 };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Equal("bad_request", ex.Code);
    }

    [Fact]
    public void LimitAtMax_IsAccepted()
    {
        var request = new QueryRequest { Model = "sales", Limit = QueryValidator.MaxLimit };

        var exception = Record.Exception(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Null(exception);
    }

    [Fact]
    public void UnknownCalculation_IsRejected()
    {
        var request = new QueryRequest { Model = "sales", Calculations = ["sales.not_a_real_calculation"] };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Equal("unknown_calculation", ex.Code);
    }

    [Fact]
    public void KnownCalculation_IsAccepted()
    {
        var request = new QueryRequest { Model = "sales", Calculations = ["sales.revenue_sum"] };

        var exception = Record.Exception(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Null(exception);
    }

    [Fact]
    public void FieldsFromUnrelatedTables_AreRejected()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Measures = ["calendar_types.calendar_type_id"],
        };

        var schema = TestFixtures.SalesSchema() with { Tables = [.. TestFixtures.SalesSchema().Tables, .. TestFixtures.CalendarSchema().Tables] };

        var ex = Assert.Throws<QueryValidationException>(() => QueryValidator.Validate(request, schema));
        Assert.Equal("no_join_path", ex.Code);
    }

    [Fact]
    public void ValidRequest_DoesNotThrow()
    {
        var request = new QueryRequest
        {
            Model = "sales",
            Dimensions = ["sales.region"],
            Measures = ["sales.revenue"],
            Filters = [new FilterCondition("sales.region", "=", "South")],
            Limit = 10,
            Offset = 0,
        };

        var exception = Record.Exception(() => QueryValidator.Validate(request, TestFixtures.SalesSchema()));
        Assert.Null(exception);
    }
}
