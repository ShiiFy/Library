using Library.Observability;
using Library.Fines.Api.Data;
using Library.Fines.Api.HealthChecks;
using Library.Fines.Api.Infrastructure;
using Library.Fines.Api.Services;
using Library.Fines.Api.Services.Interface;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration
    .GetConnectionString("FinesDb")
    ?? throw new InvalidOperationException(
        "Не настроена строка подключения ConnectionStrings:FinesDb.");

builder.Services.AddDbContext<FinesDbContext>(options =>
    options.UseNpgsql(connectionString));

var readersBaseUrl = builder.Configuration["Services:ReadersBaseUrl"]
    ?? throw new InvalidOperationException(
        "Не настроен адрес сервиса читателей.");

builder.Services.AddHttpClient<IFineService, FineService>(client =>
{
    client.BaseAddress = new Uri(readersBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});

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
var app = builder.Build();
app.UseCentralRequestLogging("Library.Fines.Api");

// Добавляем имя сервиса и идентификатор запроса в логи.
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Request-ID"] = context.TraceIdentifier;

    using (app.Logger.BeginScope(new Dictionary<string, object>
    {
        ["service"] = "fines-service",
        ["requestId"] = context.TraceIdentifier
    }))
    {
        await next(context);
    }
});

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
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

app.Run();
