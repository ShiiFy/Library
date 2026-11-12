using Library.Observability;
using Library.Integration;
using Library.Auth.Api.Data;
using Library.Auth.Api.Services;
using Library.Auth.Api.Services.Interface;
using Library.Auth.Api.Models.DbModels;
using Library.Auth.Api.Infrastructure;
using Library.Auth.Api.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using System.Threading.RateLimiting;
var builder = WebApplication.CreateBuilder(args);
builder.AddLibraryIntegration();
builder.Configuration.AddCommandLine(args);
var key = Convert.FromBase64String(builder.Configuration["Jwt:SigningKey"] ?? throw new InvalidOperationException("Настройте Jwt:SigningKey в User Secrets (Base64, 32+ случайных байта)."));
if (key.Length < 32) throw new InvalidOperationException("Jwt:SigningKey слишком короткий.");
builder.Services.AddDbContext<AuthDbContext>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("AuthDb") ?? throw new InvalidOperationException("Настройте AuthDb.")));
builder.Services.AddScoped<IPasswordHasher<AuthUser>, PasswordHasher<AuthUser>>();
builder.Services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210000);
builder.Services.AddHttpClient<ReaderProvisioner>(c => { c.BaseAddress = new Uri(builder.Configuration["Services:ReadersBaseUrl"] ?? "https://localhost:7257"); c.Timeout = TimeSpan.FromSeconds(5); });
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters { ValidateIssuer = true, ValidIssuer = builder.Configuration["Jwt:Issuer"], ValidateAudience = true, ValidAudience = builder.Configuration["Jwt:Audience"], ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(key), ValidateLifetime = true, ClockSkew = TimeSpan.Zero, ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 }, NameClaimType = "sub", RoleClaimType = "role" };
    o.Events = new JwtBearerEvents
    {
        OnTokenValidated = async c =>
        {
            if (!Guid.TryParse(c.Principal?.FindFirst("sub")?.Value, out var uid) || !Guid.TryParse(c.Principal?.FindFirst("sid")?.Value, out var sid))
            {
                c.Fail("Invalid claims");
                return;
            }
            var db = c.HttpContext.RequestServices.GetRequiredService<AuthDbContext>();
            var now = DateTime.UtcNow;
            if (!await db.Sessions.AnyAsync(x => x.Id == sid && x.UserId == uid && x.RevokedAtUtc == null && x.ExpiresAtUtc > now, c.HttpContext.RequestAborted))
                c.Fail("Session revoked");
        }
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o => { o.RejectionStatusCode = 429; o.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })); });
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: new[] { "ready" });
builder.Logging.AddJsonConsole();
builder.Services.AddCentralRequestLogging();
var app = builder.Build();
app.UseCentralRequestLogging("Library.Auth.Api");
await app.MigrateLibraryDatabaseAsync<AuthDbContext>();
var promoteIndex = Array.IndexOf(args, "--promote-user");
if (promoteIndex >= 0)
{
    if (promoteIndex + 1 >= args.Length) throw new InvalidOperationException("Укажите email существующего пользователя.");
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
    var email = args[promoteIndex + 1].Trim().ToUpperInvariant();
    var count = await db.Users.Where(x => x.Email == email).ExecuteUpdateAsync(s => s.SetProperty(x => x.Role, "admin"));
    if (count != 1) throw new InvalidOperationException("Пользователь не найден.");
    Console.WriteLine("Роль admin назначена. Выполните новый вход.");
    return;
}
app.UseLibraryAccess("Auth");
app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(async (c, next) => { c.Response.Headers.CacheControl = "no-store"; await next(c); });
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled")) app.MapOpenApi();
app.MapControllers();
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });
app.Run();






