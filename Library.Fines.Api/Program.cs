using Library.Integration;
using Library.Observability;
using Library.Fines.Api.Data;
using Library.Fines.Api.HealthChecks;
using Library.Fines.Api.Infrastructure;
using Library.Fines.Api.Services;
using Library.Fines.Api.Services.Interface;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddLibraryIntegration();
builder.Configuration.AddCommandLine(args);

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
builder.Services.AddScoped<LoanChargeService>();
builder.Services.AddHostedService<NotificationRelay>(sp=>new NotificationRelay(sp.GetRequiredService<IServiceScopeFactory>(),sp.GetRequiredService<IHttpClientFactory>(),sp.GetRequiredService<IConfiguration>(),sp.GetRequiredService<ILogger<NotificationRelay>>()){Read=async(sp,ct)=>{var db=sp.GetRequiredService<Library.Fines.Api.Data.FinesDbContext>();var rows=await db.Fines.AsNoTracking().Where(x=>x.Status!=Library.Fines.Api.Models.Enums.FineStatus.Cancelled).ToListAsync(ct);return rows.Select(x=>new NotificationEvent(NotificationRelay.EventId(x.Id,"fineCharged"),x.ReaderId,"fineCharged",$"Начислен штраф {x.Id}: {x.Amount:F2}.")).ToList();}});
var app = builder.Build();
await app.MigrateLibraryDatabaseAsync<FinesDbContext>();
app.UseLibraryAccess("Fines");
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





