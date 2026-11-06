using Library.Integration;
using Library.Logging.Api.Data;
using Library.Logging.Api.Infrastructure;
using Library.Logging.Api.HealthChecks;
using Library.Logging.Api.Services;
using Library.Logging.Api.Services.Interface;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
var builder = WebApplication.CreateBuilder(args);
builder.AddLibraryIntegration();
builder.Configuration.AddCommandLine(args);
builder.Services.AddDbContext<LoggingDbContext>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("LoggingDb") ?? throw new InvalidOperationException("Настройте LoggingDb.")));
builder.Services.AddScoped<ILogService, LogService>();

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: new[] { "ready" });
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => { o.IncludeScopes = true; o.UseUtcTimestamp = true; });
var app = builder.Build();
await app.MigrateLibraryDatabaseAsync<LoggingDbContext>();
app.UseLibraryAccess("Logging");
app.Use(async (context, next) => { context.Response.Headers["X-Request-ID"] = context.TraceIdentifier; using (app.Logger.BeginScope(new Dictionary<string, object> { { "service", "logging" }, { "requestId", context.TraceIdentifier } })) { await next(context); } });
app.UseExceptionHandler();
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled")) app.MapOpenApi();
app.UseHttpsRedirection();
app.MapControllers();
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });
app.Run();


