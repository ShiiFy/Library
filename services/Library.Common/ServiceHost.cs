using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

namespace Library.Common;

public static class ServiceHost
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static WebApplication Build<TDb>(string[] args, string service, Action<IServiceCollection>? setup = null)
        where TDb : ServiceDb
    {
        var builder = WebApplication.CreateBuilder(args);
        var config = builder.Configuration;
        var dataPath = Path.GetFullPath(config["Data:Directory"] ?? "data", builder.Environment.ContentRootPath);
        Directory.CreateDirectory(dataPath);
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataPath, service + "_db.sqlite"),
            DefaultTimeout = 3
        };

        builder.Services.AddDbContextFactory<TDb>(options => options.UseSqlite(connection.ToString()));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(new ServiceIdentity(service));
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
        builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions["requestId"] = context.HttpContext.TraceIdentifier);
        builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info.Title = $"Library · {service}";
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            };
            return Task.CompletedTask;
        }).AddOperationTransformer((operation, context, _) =>
        {
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;
            if (metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any())
            {
                operation.Security =
                [
                    new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
                    }
                ];
            }
            return Task.CompletedTask;
        }));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddHttpClient("library", client => client.Timeout = TimeSpan.FromSeconds(3));
        builder.Services.AddSingleton<ServiceClient>();
        builder.Services.AddHostedService<OutboxWorker<TDb>>();
        setup?.Invoke(builder.Services);
        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole(options =>
        {
            options.IncludeScopes = true;
            options.UseUtcTimestamp = true;
            options.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
        });
        builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);

        var internalKey = config["Auth:InternalKey"];
        if (internalKey is null || Encoding.UTF8.GetByteCount(internalKey) < 32)
            throw new InvalidOperationException("Set Auth__InternalKey to at least 32 bytes.");

        var authority = config["Auth:Authority"];
        var audience = config["Auth:Audience"] ?? "library-api";
        var issuer = config["Auth:Issuer"];
        var signingKey = config["Auth:SigningKey"];
        if (string.IsNullOrWhiteSpace(authority))
        {
            if (string.IsNullOrWhiteSpace(issuer) && builder.Environment.IsDevelopment())
            {
                issuer = "library-demo";
                signingKey = config["Auth:DemoSigningKey"];
            }
            if (string.IsNullOrWhiteSpace(issuer) || signingKey is null || Encoding.UTF8.GetByteCount(signingKey) < 32)
                throw new InvalidOperationException(
                    "Configure Auth__Authority or Auth__Issuer with Auth__SigningKey. Development also supports Auth__DemoSigningKey.");
        }

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters.RoleClaimType = config["Auth:RoleClaim"] ?? "role";
                options.TokenValidationParameters.NameClaimType = "sub";
                options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
                options.Audience = audience;
                if (!string.IsNullOrWhiteSpace(authority))
                {
                    options.Authority = authority;
                }
                else
                {
                    options.TokenValidationParameters.ValidIssuer = issuer;
                    options.TokenValidationParameters.IssuerSigningKey =
                        new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey!));
                    options.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.HmacSha256];
                }
                options.IncludeErrorDetails = false;
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        if (!Guid.TryParse(context.Principal?.FindFirstValue("sub"), out var id) || id == Guid.Empty)
                            context.Fail("The subject must be a non-empty UUID.");
                        return Task.CompletedTask;
                    }
                };
            })
            .AddScheme<AuthenticationSchemeOptions, InternalAuthentication>("Internal", _ => { });
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("Staff", policy => policy.RequireRole("librarian", "admin"))
            .AddPolicy("Internal", policy => policy.AddAuthenticationSchemes("Internal").RequireAuthenticatedUser());

        var app = builder.Build();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TDb>();
            db.Database.EnsureCreated();
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
        }

        app.Use(async (context, next) =>
        {
            var supplied = context.Request.Headers["X-Request-Id"].ToString();
            if (Guid.TryParse(supplied, out var id))
                context.TraceIdentifier = id.ToString();
            else
                context.TraceIdentifier = Guid.NewGuid().ToString();

            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Request-Id"] = context.TraceIdentifier;
                return Task.CompletedTask;
            });
            using var scope = app.Logger.BeginScope(new Dictionary<string, object>
            {
                ["service"] = service,
                ["request_id"] = context.TraceIdentifier
            });
            var started = System.Diagnostics.Stopwatch.StartNew();
            await next(context);
            app.Logger.LogInformation("{Method} {Path} returned {Status} in {ElapsedMs} ms",
                context.Request.Method, context.Request.Path, context.Response.StatusCode, started.ElapsedMilliseconds);
        });
        app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
        {
            var error = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()!.Error;
            var failure = error switch
            {
                ApiError known => known,
                BadHttpRequestException bad => new ApiError(bad.StatusCode, "Invalid request."),
                SqliteException { SqliteErrorCode: 5 or 6 } => ApiError.Unavailable("Database is busy. Retry the request."),
                DbUpdateException { InnerException: SqliteException { SqliteErrorCode: 5 or 6 } } =>
                    ApiError.Unavailable("Database is busy. Retry the request."),
                _ => new ApiError(500, "An internal error occurred.")
            };
            await Results.Problem(statusCode: failure.Status, title: failure.Message).ExecuteAsync(context);
        }));
        app.UseStatusCodePages(async status => await Results.Problem(
            statusCode: status.HttpContext.Response.StatusCode).ExecuteAsync(status.HttpContext));
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapOpenApi().AllowAnonymous();
        app.MapGet("/health", () => TypedResults.Ok(new { status = "healthy", service })).AllowAnonymous();
        app.MapGet("/ready", async (HttpContext context, CancellationToken ct) =>
        {
            var db = context.RequestServices.GetRequiredService<TDb>();
            return await db.Database.CanConnectAsync(ct)
                ? Results.Ok(new { status = "ready", service })
                : Results.Problem(statusCode: 503, title: "Database unavailable.");
        }).AllowAnonymous();
        return app;
    }
}

public sealed record ServiceIdentity(string Name);

public sealed class ApiError(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
    public static ApiError Bad(string message) => new(400, message);
    public static ApiError Forbidden() => new(403, "This resource belongs to another reader.");
    public static ApiError Missing(string resource) => new(404, $"{resource} not found.");
    public static ApiError Conflict(string message) => new(409, message);
    public static ApiError Unavailable(string message) => new(503, message);
}

public static class Access
{
    public static Guid Subject(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue("sub")!);
    public static bool IsStaff(this ClaimsPrincipal user) => user.IsInRole("librarian") || user.IsInRole("admin");

    public static void RequireOwner(this ClaimsPrincipal user, Guid readerId)
    {
        if (!user.IsStaff() && user.Subject() != readerId)
            throw ApiError.Forbidden();
    }

    public static string Text(string? value, int max, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > max)
            throw ApiError.Bad($"{field} must contain 1–{max} characters.");
        return text;
    }

    public static void Ids(params Guid[] ids)
    {
        if (ids.Contains(Guid.Empty))
            throw ApiError.Bad("Identifiers must be non-empty UUIDs.");
    }
}

public sealed class InternalAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IConfiguration configuration) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var expected = Encoding.UTF8.GetBytes(configuration["Auth:InternalKey"]!);
        var supplied = Encoding.UTF8.GetBytes(Request.Headers["X-Library-Key"].ToString());
        if (!CryptographicOperations.FixedTimeEquals(supplied, expected))
            return Task.FromResult(AuthenticateResult.Fail("Invalid internal credential."));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "library-service")], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
