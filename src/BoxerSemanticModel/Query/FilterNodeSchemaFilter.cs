using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace BoxerSemanticModel.Query;

/// <summary>
/// FilterNode is abstract with a custom JsonConverter, so Swashbuckle's reflection-based
/// generator can't see FilterCondition/FilterGroup and renders it as an opaque, propertyless
/// object (`{"type":"object","additionalProperties":false}`). That's why Swagger's schema/model
/// view for `filters` shows no real shape — this filter replaces it with a proper `oneOf`
/// referencing both concrete shapes, so the UI (and any generated client) can see that each
/// filter node is either a `{field, op, value}` leaf or a `{operator, conditions}` group.
/// </summary>
public sealed class FilterNodeSchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type != typeof(FilterNode))
        {
            return;
        }

        var conditionSchema = context.SchemaGenerator.GenerateSchema(typeof(FilterCondition), context.SchemaRepository);
        var groupSchema = context.SchemaGenerator.GenerateSchema(typeof(FilterGroup), context.SchemaRepository);

        schema.Type = null;
        schema.Properties.Clear();
        schema.AdditionalPropertiesAllowed = true;
        schema.AdditionalProperties = null;
        schema.OneOf = [conditionSchema, groupSchema];
    }
}
