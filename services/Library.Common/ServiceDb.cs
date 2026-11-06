using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Library.Common;

public abstract class ServiceDb(DbContextOptions options) : DbContext(options)
{
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<ReceivedMessage> Received => Set<ReceivedMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

    // SQLite serializes writers. Begin the write transaction before reading business state.
    public Task<IDbContextTransaction> Write(CancellationToken ct) => Database.BeginTransactionAsync(ct);

    public Guid Send<T>(string service, string path, T body, DateTime now, Guid? afterId = null)
    {
        var message = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Service = service,
            Path = path,
            Body = JsonSerializer.Serialize(body, ServiceHost.Json),
            CreatedAt = now,
            AfterId = afterId,
            NextAttempt = now
        };
        Outbox.Add(message);
        return message.Id;
    }

    public async Task<bool> Accept(Guid id, CancellationToken ct)
    {
        Access.Ids(id);
        if (await Received.FindAsync([id], ct) is not null)
            return false;
        Received.Add(new ReceivedMessage { Id = id });
        return true;
    }

    public async Task Commit(IDbContextTransaction transaction, CancellationToken ct)
    {
        await SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}

public sealed class UtcDateTimeConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
    value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

public sealed class ReceivedMessage
{
    public Guid Id { get; set; }
}

public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public required string Service { get; init; }
    public required string Path { get; init; }
    public required string Body { get; init; }
    public DateTime CreatedAt { get; init; }
    public Guid? AfterId { get; init; }
    public DateTime NextAttempt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public int Attempts { get; set; }
}

public sealed class OutboxWorker<TDb>(
    IDbContextFactory<TDb> factory,
    ServiceClient client,
    TimeProvider clock,
    ServiceIdentity service,
    ILogger<OutboxWorker<TDb>> log) : BackgroundService where TDb : ServiceDb
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var scope = log.BeginScope(new Dictionary<string, object> { ["service"] = service.Name });
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await Deliver(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(error, "Could not process the outbox");
            }
        }
    }

    private async Task Deliver(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var batch = await db.Outbox.Where(message => message.DeliveredAt == null && message.NextAttempt <= now &&
                (message.AfterId == null || db.Outbox.Any(before => before.Id == message.AfterId && before.DeliveredAt != null)))
            .OrderBy(message => message.CreatedAt).Take(20).ToListAsync(ct);

        foreach (var message in batch)
        {
            using var scope = log.BeginScope(new Dictionary<string, object> { ["request_id"] = message.Id });
            try
            {
                await client.Deliver(message, ct);
                message.DeliveredAt = clock.GetUtcNow().UtcDateTime;
            }
            catch (ApiError error)
            {
                message.Attempts++;
                var delay = TimeSpan.FromSeconds(Math.Min(60, Math.Pow(2, Math.Min(message.Attempts, 6))));
                message.NextAttempt = clock.GetUtcNow().UtcDateTime + delay;
                log.LogWarning("Delivery to {Target} failed on attempt {Attempt}: {Error}",
                    message.Service, message.Attempts, error.Message);
            }
            await db.SaveChangesAsync(ct);
        }
    }
}

public interface IRecurringJob
{
    Task Run(CancellationToken ct);
}

public sealed class RecurringWorker<TJob>(
    IServiceScopeFactory scopes,
    IConfiguration config,
    ServiceIdentity service,
    ILogger<RecurringWorker<TJob>> log) : BackgroundService where TJob : class, IRecurringJob
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var logScope = log.BeginScope(new Dictionary<string, object> { ["service"] = service.Name });
        var seconds = Math.Clamp(config.GetValue("Jobs:IntervalSeconds", 10), 1, 3600);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<TJob>().Run(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(error, "Periodic job failed");
            }
        }
    }
}
