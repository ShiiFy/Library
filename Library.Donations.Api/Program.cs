using Library.Integration;
using Library.Observability;
using Library.Donations.Api.Data;
using Library.Donations.Api.Infrastructure;
using Library.Donations.Api.HealthChecks;
using Library.Donations.Api.Services;
using Library.Donations.Api.Services.Interface;
using Library.Donations.Api.Clients;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
var builder = WebApplication.CreateBuilder(args);
builder.AddLibraryIntegration();
builder.Configuration.AddCommandLine(args);
var connection = builder.Configuration.GetConnectionString("DonationsDb") ?? throw new InvalidOperationException("Настройте ConnectionStrings:DonationsDb.");
builder.Services.AddDbContext<DonationsDbContext>(o => o.UseNpgsql(connection));
builder.Services.AddScoped<IDonationService, DonationService>();
builder.Services.AddScoped<DependenciesClient>();
builder.Services.AddHttpClient("Catalog", c => { c.BaseAddress = new Uri(builder.Configuration["Services:CatalogBaseUrl"]!); c.Timeout = TimeSpan.FromSeconds(5); });
builder.Services.AddHttpClient("Readers", c => { c.BaseAddress = new Uri(builder.Configuration["Services:ReadersBaseUrl"]!); c.Timeout = TimeSpan.FromSeconds(5); });
builder.Services.AddHttpClient("Inventory", c => { c.BaseAddress = new Uri(builder.Configuration["Services:InventoryBaseUrl"]!); c.Timeout = TimeSpan.FromSeconds(5); });
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: new[] { "ready" });
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => { o.IncludeScopes = true; o.UseUtcTimestamp = true; o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ"; });
builder.Services.AddCentralRequestLogging();
var app = builder.Build();
await app.MigrateLibraryDatabaseAsync<DonationsDbContext>();
app.UseLibraryAccess("Donations");
app.UseCentralRequestLogging("Library.Donations.Api");
app.Use(async (context, next) => { context.Response.Headers["X-Request-ID"] = context.TraceIdentifier; using (app.Logger.BeginScope(new Dictionary<string, object> { { "service", "donations-service" }, { "requestId", context.TraceIdentifier } })) { await next(context); } });
app.UseExceptionHandler();
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled")) app.MapOpenApi();
app.UseHttpsRedirection();
app.MapControllers();
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });
app.Run();







