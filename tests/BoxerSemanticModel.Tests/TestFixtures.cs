using BoxerSemanticModel.Models;

namespace BoxerSemanticModel.Tests;

public static class TestFixtures
{
    /// <summary>Mirrors the requirement doc's `sales` example fixtures (region/year/revenue).</summary>
    public static ModelSchema SalesSchema() => new(
        "sales",
        [
            new TableInfo("sales", [
                new ColumnInfo("region", ColumnDataType.String),
                new ColumnInfo("year", ColumnDataType.Integer),
                new ColumnInfo("revenue", ColumnDataType.Decimal),
                new ColumnInfo("customer_id", ColumnDataType.Integer),
            ]),
        ]);

    /// <summary>Two FK-related tables, mirroring the reported calendar/calendar_types case.</summary>
    public static ModelSchema CalendarSchema() => new(
        "calendar",
        [
            new TableInfo("calendar", [
                new ColumnInfo("year_month", ColumnDataType.String),
                new ColumnInfo("calendar_date", ColumnDataType.Date),
                new ColumnInfo("calendar_type_id", ColumnDataType.Integer),
            ]),
            new TableInfo("calendar_types", [
                new ColumnInfo("calendar_type_id", ColumnDataType.Integer),
                new ColumnInfo("name", ColumnDataType.String),
            ]),
        ],
        [
            new RelationshipInfo("calendar", "calendar_type_id", "calendar_types", "calendar_type_id"),
        ]);

    /// <summary>A→B→C chain of FK relationships, to exercise multi-hop join resolution.</summary>
    public static ModelSchema ChainedSchema() => new(
        "chain",
        [
            new TableInfo("a", [new ColumnInfo("id", ColumnDataType.Integer), new ColumnInfo("b_id", ColumnDataType.Integer)]),
            new TableInfo("b", [new ColumnInfo("id", ColumnDataType.Integer), new ColumnInfo("c_id", ColumnDataType.Integer)]),
            new TableInfo("c", [new ColumnInfo("id", ColumnDataType.Integer), new ColumnInfo("name", ColumnDataType.String)]),
        ],
        [
            new RelationshipInfo("a", "b_id", "b", "id"),
            new RelationshipInfo("b", "c_id", "c", "id"),
        ]);
}
