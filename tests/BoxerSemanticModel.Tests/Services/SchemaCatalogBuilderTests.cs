using BoxerSemanticModel.Models;
using BoxerSemanticModel.Services;
using Xunit;

namespace BoxerSemanticModel.Tests.Services;

public sealed class SchemaCatalogBuilderTests
{
    [Fact]
    public void StringColumn_BecomesADimension_NotAMeasure()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        Assert.Contains(result.Dimensions, d => d.Name == "sales.region" && d.Type == "string");
        Assert.DoesNotContain(result.Measures, m => m.Name == "sales.region");
    }

    [Fact]
    public void RequiredFilters_DefaultsToCalendarTypeId()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        Assert.NotNull(result.RequiredFilters);
        Assert.Equal(new[] { "calendar_type_id" }, result.RequiredFilters);
    }

    [Fact]
    public void NumericColumns_BecomeMeasures_NotDimensions()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        Assert.Contains(result.Measures, m => m.Name == "sales.revenue");
        Assert.Contains(result.Measures, m => m.Name == "sales.year");
        Assert.DoesNotContain(result.Dimensions, d => d.Name == "sales.revenue");
    }

    // "calculations is related to COUNT and SUM details" — one calculation per suggested aggregation
    [Fact]
    public void IntegerMeasure_ProducesSumAndCountCalculations()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        Assert.Contains(result.Calculations, c => c.Name == "sales.year_sum" && c.Formula == "SUM(sales.year)");
        Assert.Contains(result.Calculations, c => c.Name == "sales.year_count" && c.Formula == "COUNT(sales.year)");
    }

    [Fact]
    public void DecimalMeasure_ProducesOnlyASumCalculation()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        Assert.Contains(result.Calculations, c => c.Name == "sales.revenue_sum" && c.Formula == "SUM(sales.revenue)");
        Assert.DoesNotContain(result.Calculations, c => c.Name == "sales.revenue_count");
    }

    [Fact]
    public void StringDimension_ProducesNoCalculations()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        Assert.DoesNotContain(result.Calculations, c => c.Inputs.Contains("sales.region"));
    }

    // A table's first two measures (declared order) pair into a COUNT ratio calculation.
    [Fact]
    public void TableWithTwoOrMoreMeasures_ProducesACountRatioCalculation()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        Assert.Contains(result.Calculations, c =>
            c.Name == "sales.year_to_revenue_count_ratio" &&
            c.Formula == "COUNT(sales.year) / COUNT(sales.revenue)" &&
            c.Inputs.SequenceEqual(["sales.year", "sales.revenue"]));
    }

    [Fact]
    public void TableWithFewerThanTwoMeasures_ProducesNoCountRatioCalculation()
    {
        var schema = new ModelSchema("sales", [
            new TableInfo("sales", [
                new ColumnInfo("region", ColumnDataType.String),
                new ColumnInfo("revenue", ColumnDataType.Decimal),
            ]),
        ]);

        var result = SchemaCatalogBuilder.Build(schema);

        Assert.DoesNotContain(result.Calculations, c => c.Inputs.Count == 2);
    }

    [Fact]
    public void DecimalType_RendersWithPrecisionAndScale()
    {
        var schema = new ModelSchema("sales", [
            new TableInfo("sales", [new ColumnInfo("revenue", ColumnDataType.Decimal, Precision: 38, Scale: 6)]),
        ]);

        var result = SchemaCatalogBuilder.Build(schema);

        Assert.Equal("decimal(38, 6)", result.Measures.Single().Type);
    }

    // Calculation response contract: name, label, formula, inputs, format, decimals, type, source_model.
    [Fact]
    public void SumCalculation_CarriesSourceColumnType()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        // TestFixtures.SalesSchema()'s "revenue" column carries no explicit precision/scale,
        // so CatalogTypeName renders as the bare "decimal" fallback — see DecimalType_RendersWithPrecisionAndScale
        // for the precision/scale-qualified case.
        var sum = result.Calculations.Single(c => c.Name == "sales.revenue_sum");
        Assert.Equal("decimal", sum.Type);
    }

    [Fact]
    public void CountCalculation_IsIntegerTyped()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        var count = result.Calculations.Single(c => c.Name == "sales.year_count");
        Assert.Equal("integer", count.Type);
    }

    [Fact]
    public void CountRatioCalculation_IsDecimalTyped()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        var ratio = result.Calculations.Single(c => c.Name == "sales.year_to_revenue_count_ratio");
        Assert.Equal("decimal(38, 6)", ratio.Type);
    }

    [Fact]
    public void SourceModel_IsNull_NoConfigSourceYet()
    {
        var result = SchemaCatalogBuilder.Build(TestFixtures.SalesSchema());

        Assert.All(result.Dimensions, d => Assert.Null(d.SourceModel));
        Assert.All(result.Measures, m => Assert.Null(m.SourceModel));
    }
}
