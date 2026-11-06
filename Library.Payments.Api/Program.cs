using Library.Integration;
using Library.Observability;
using Library.Payments.Api.Clients;
using Library.Payments.Api.Data;
using Library.Payments.Api.HealthChecks;
using Library.Payments.Api.Infrastructure;
using Library.Payments.Api.Services;
using Library.Payments.Api.Services.Interface;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddLibraryIntegration();
builder.Configuration.AddCommandLine(args);
var connection = builder.Configuration.GetConnectionString("PaymentsDb")
    ?? throw new InvalidOperationException("Настройте ConnectionStrings:PaymentsDb через User Secrets.");
builder.Services.AddDbContext<PaymentsDbContext>(options => options.UseNpgsql(connection));
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddHttpClient<FinesClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:FinesBaseUrl"]
        ?? throw new InvalidOperationException("Не настроен Services:FinesBaseUrl."));
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["requestId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
});
builder.Services.AddCentralRequestLogging();
builder.Services.AddHostedService<NotificationRelay>(sp=>new NotificationRelay(sp.GetRequiredService<IServiceScopeFactory>(),sp.GetRequiredService<IHttpClientFactory>(),sp.GetRequiredService<IConfiguration>(),sp.GetRequiredService<ILogger<NotificationRelay>>()){Read=async(sp,ct)=>{var db=sp.GetRequiredService<Library.Payments.Api.Data.PaymentsDbContext>();var rows=await db.Payments.AsNoTracking().Where(x=>x.Status=="Succeeded"||x.Status=="Rejected").ToListAsync(ct);return rows.Select(x=>new NotificationEvent(NotificationRelay.EventId(x.Id,x.Status),x.ReaderId,x.Status=="Succeeded"?"paymentSucceeded":"paymentFailed",$"Платёж {x.Id}: {x.Status}.")).ToList();}});
var app = builder.Build();
await app.MigrateLibraryDatabaseAsync<PaymentsDbContext>();
app.UseLibraryAccess("Payments");
app.UseCentralRequestLogging("Library.Payments.Api");
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Request-ID"] = context.TraceIdentifier;
    using (app.Logger.BeginScope(new Dictionary<string, object>
    {
        ["service"] = "payments-service", ["requestId"] = context.TraceIdentifier
    })) await next(context);
});
app.UseExceptionHandler();
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled")) app.MapOpenApi();
app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/ready", new HealthCheckOptions { Predicate = x => x.Tags.Contains("ready") });
app.Run();




