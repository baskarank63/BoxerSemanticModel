using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace BoxerSemanticModel.Query;

/// <summary>
/// Attaches a realistic example to the QueryRequest schema in Swagger, matching the
/// nested AND/OR filter shape from the requirement doc. Note: that original sample had
/// a raw `"string"` literal mixed into a `conditions` array alongside filter objects —
/// that's not a supported shape (a filter tree node must be either a `{field, op,
/// value}` leaf or a `{operator, conditions}` group; a bare string is neither), so this
/// example uses only well-formed leaves/groups instead of reproducing that oddity.
/// </summary>
public sealed class QueryRequestSchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type != typeof(QueryRequest))
        {
            return;
        }

        schema.Example = new OpenApiObject
        {
            ["model"] = new OpenApiString("sales"),
            ["dimensions"] = new OpenApiArray { new OpenApiString("sales.region") },
            ["measures"] = new OpenApiArray { new OpenApiString("sales.revenue") },
            // The top-level `filters` array is itself implicitly AND-ed: this shows a bare
            // leaf condition alongside a nested OR group as siblings, so both supported
            // node shapes ({field, op, value} and {operator, conditions}) are visible at once,
            // in addition to the group's own AND/OR nesting.
            ["filters"] = new OpenApiArray
            {
                new OpenApiObject
                {
                    ["field"] = new OpenApiString("sales.region"),
                    ["op"] = new OpenApiString("="),
                    ["value"] = new OpenApiString("South"),
                },
                new OpenApiObject
                {
                    ["operator"] = new OpenApiString("OR"),
                    ["conditions"] = new OpenApiArray
                    {
                        new OpenApiObject
                        {
                            ["field"] = new OpenApiString("sales.year"),
                            ["op"] = new OpenApiString("="),
                            ["value"] = new OpenApiInteger(2025),
                        },
                        new OpenApiObject
                        {
                            ["field"] = new OpenApiString("sales.year"),
                            ["op"] = new OpenApiString("="),
                            ["value"] = new OpenApiInteger(2026),
                        },
                    },
                },
            },
            // OrderByClause binds `field`/`desc` (QueryRequest.cs) — `desc` is a boolean:
            // false = ascending, true = descending.
            ["order_by"] = new OpenApiArray
            {
                new OpenApiObject
                {
                    ["field"] = new OpenApiString("calendar.year_month"),
                    ["desc"] = new OpenApiBoolean(false),
                },
            },
            ["limit"] = new OpenApiInteger(100),
            ["offset"] = new OpenApiInteger(0),
            ["anchor_date"] = new OpenApiNull(),
        };
    }
}
