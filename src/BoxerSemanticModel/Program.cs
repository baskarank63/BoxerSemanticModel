using BoxerSemanticModel.Auth;
using BoxerSemanticModel.Caching;
using BoxerSemanticModel.Configuration;
using BoxerSemanticModel.Data;
using BoxerSemanticModel.ErrorHandling;
using BoxerSemanticModel.Models;
using BoxerSemanticModel.Query;
using BoxerSemanticModel.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// --- File logging: rotating files (size + count capped), plus a periodic cleanup pass ---
var fileLoggingOptions = builder.Configuration.GetSection(FileLoggingOptions.SectionName).Get<FileLoggingOptions>() ?? new FileLoggingOptions();
builder.Host.UseBoxerFileLogging(fileLoggingOptions, builder.Environment.ContentRootPath);

// --- Configuration (group 1) ---
builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.SectionName));
builder.Services.Configure<QueryExecutionOptions>(builder.Configuration.GetSection(QueryExecutionOptions.SectionName));
builder.Services.Configure<SelfIssuedTokenOptions>(builder.Configuration.GetSection(SelfIssuedTokenOptions.SectionName));
builder.Services.Configure<FileLoggingOptions>(builder.Configuration.GetSection(FileLoggingOptions.SectionName));
builder.Services.AddHostedService<LogRetentionCleanupService>();

// --- Cache backend: Memory or Redis, configuration-driven (group 2) ---
builder.Services.AddBoxerCaching(builder.Configuration);

// --- Database provider resolution (StarRocks) ---
builder.Services.AddSingleton<IDatabaseProviderResolver, DatabaseProviderResolver>();

// --- Application services (group 5) ---
builder.Services.AddSingleton<IModelService, ModelService>();
builder.Services.AddSingleton<ISchemaService, SchemaService>();
builder.Services.AddSingleton<IQueryService, QueryService>();
builder.Services.AddSingleton<ISelfIssuedTokenService, SelfIssuedTokenService>();
builder.Services.AddSingleton<ICalendarTypesService, CalendarTypesService>();

// --- Authentication: dual-issuer bearer (Keycloak + self-issued) (group 8 / 11) ---
builder.Services.AddBoxerAuthentication(builder.Configuration);
builder.Services.AddAuthorization();

// Model-binding failures (malformed JSON, a field with the wrong JSON type, e.g.
// "limit": "abc") happen before any controller action runs, so ExceptionHandlingMiddleware
// never sees them — ASP.NET Core would otherwise write its own default ProblemDetails body
// here instead of the api-error-handling spec's flat `{detail, sql, code}` shape.
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var detail = string.Join(" ", context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .Where(m => !string.IsNullOrWhiteSpace(m)));

            var body = new ErrorResponseDto(
                string.IsNullOrWhiteSpace(detail) ? "The request body is malformed or invalid." : detail,
                null,
                "bad_request");

            return new BadRequestObjectResult(body);
        };
    });

// --- OpenAPI ---
// Swagger UI intentionally shows only the self-issued bearer flow, not the Keycloak
// OAuth2AuthorizationCodeBearer scheme: that scheme still exists in the OpenAPI contract
// (api-authentication spec) and the actual auth pipeline still validates Keycloak-issued
// tokens (design decision 22, dual-issuer), but a real Keycloak realm isn't reachable from
// this mock/demo environment, so surfacing its login dialog here would be a dead end.
// Swap `builder.Environment.IsDevelopment()` (or a dedicated config flag) to bring the
// Keycloak dialog back once this is pointed at a real environment that has it.
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Boxer Semantic API v1", Version = "v1" });

    options.AddSecurityDefinition("SelfIssuedBearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the access_token returned by POST /api/v1/token.",
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "SelfIssuedBearer" } },
            []
        },
    });

    options.SchemaFilter<QueryRequestSchemaFilter>();
    options.SchemaFilter<FilterNodeSchemaFilter>();
});

var app = builder.Build();

// Force auth configuration (including the SelfIssuedToken signing-key resolution in
// AuthenticationSetup.ResolveSigningKey) to materialize now, at startup, rather than
// lazily on the first incoming request — a missing production secret should fail the
// deploy, not surface as a 500 on every route once traffic arrives.
app.Services.GetRequiredService<IOptions<SelfIssuedTokenOptions>>();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "Boxer Semantic API v1");
    options.OAuthUsePkce();
});

// --- Cross-cutting middleware (api-error-handling spec) ---
app.UseMiddleware<RequestIdMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<RequestLoggingMiddleware>();

// Skipped in Development: Swagger/local testing routinely hits the http port directly
// (see Properties/launchSettings.json's "http" profile), and redirecting that to the https
// port is a cross-origin hop with no CORS policy configured — the browser blocks the
// response and callers see a generic "Failed to fetch" with no indication why.
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

// Exposed for WebApplicationFactory-based integration tests.
public partial class Program;
