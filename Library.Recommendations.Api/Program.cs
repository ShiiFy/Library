using Library.Integration;
using Library.Observability;
using Library.Recommendations.Api.Data;
using Library.Recommendations.Api.Infrastructure;
using Library.Recommendations.Api.HealthChecks;
using Library.Recommendations.Api.Services;
using Library.Recommendations.Api.Services.Interface;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
var builder = WebApplication.CreateBuilder(args);
builder.AddLibraryIntegration();
builder.Configuration.AddCommandLine(args);
builder.Services.AddDbContext<RecommendationsDbContext>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("RecommendationsDb") ?? throw new InvalidOperationException("Настройте RecommendationsDb.")));
builder.Services.AddScoped<IRecommendationService, RecommendationService>();
builder.Services.AddScoped<Library.Recommendations.Api.Clients.LibraryClient>();
foreach (var name in new[] { "Readers", "Catalog", "Reviews", "Loans" }) builder.Services.AddHttpClient(name, c => { c.BaseAddress = new Uri(builder.Configuration[$"Services:{name}BaseUrl"]!); c.Timeout = TimeSpan.FromSeconds(10); });
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: new[] { "ready" });
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => { o.IncludeScopes = true; o.UseUtcTimestamp = true; });
builder.Services.AddCentralRequestLogging();
var app = builder.Build();
await app.MigrateLibraryDatabaseAsync<RecommendationsDbContext>();
app.UseLibraryAccess("Recommendations");
app.UseCentralRequestLogging("Library.Recommendations.Api");
app.Use(async (context, next) => { context.Response.Headers["X-Request-ID"] = context.TraceIdentifier; using (app.Logger.BeginScope(new Dictionary<string, object> { { "service", "recommendations" }, { "requestId", context.TraceIdentifier } })) { await next(context); } });
app.UseExceptionHandler();
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled")) app.MapOpenApi();
app.UseHttpsRedirection();
app.MapControllers();
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });
app.Run();




