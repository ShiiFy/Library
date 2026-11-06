using Library.Integration;
using Library.Observability;
using Library.Readers.Api.Data;
using Library.Readers.Api.HealthChecks;
using Library.Readers.Api.Infrastructure;
using Library.Readers.Api.Services;
using Library.Readers.Api.Services.Interface;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddLibraryIntegration();
builder.Configuration.AddCommandLine(args);

var connectionString = builder.Configuration
    .GetConnectionString("ReadersDb")
    ?? throw new InvalidOperationException(
        "Не настроена строка подключения ConnectionStrings:ReadersDb.");

builder.Services.AddDbContext<ReadersDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<IReaderService, ReaderService>();

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions["requestId"] =
            context.HttpContext.TraceIdentifier;
    };
});

builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>(
        "database",
        tags: new[] { "ready" });

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
});

builder.Services.AddCentralRequestLogging();
builder.Services.AddScoped<ReaderProvisioningService>();
var app = builder.Build();
await app.MigrateLibraryDatabaseAsync<ReadersDbContext>();
app.UseLibraryAccess("Readers");
app.UseCentralRequestLogging("Library.Readers.Api");

// Добавляем имя сервиса и идентификатор запроса в логи.
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Request-ID"] = context.TraceIdentifier;

    using (app.Logger.BeginScope(new Dictionary<string, object>
    {
        ["service"] = "readers-service",
        ["requestId"] = context.TraceIdentifier
    }))
    {
        await next(context);
    }
});

app.UseExceptionHandler();

if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthorization();

app.MapControllers();

// Проверяет только способность приложения отвечать.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = _ => false
});

// Проверяет зарегистрированные зависимости с тегом ready.
app.MapHealthChecks("/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

app.MapIntegrationEndpoints();
app.Run();




