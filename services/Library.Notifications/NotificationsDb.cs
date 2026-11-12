using Library.Common;
using Microsoft.EntityFrameworkCore;

namespace Library.Notifications;

public sealed class NotificationsDb(DbContextOptions<NotificationsDb> options) : ServiceDb(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Preferences> Preferences => Set<Preferences>();
    public DbSet<DeliveryAttempt> Attempts => Set<DeliveryAttempt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Preferences>().HasKey(prefs => prefs.ReaderId);
        modelBuilder.Entity<Notification>().HasIndex(item => new { item.ReaderId, item.Status });
        modelBuilder.Entity<DeliveryAttempt>().HasOne<Notification>().WithMany()
            .HasForeignKey(attempt => attempt.NotificationId);
    }
}

public enum DeliveryStatus { Pending, Delivered, Suppressed }

public sealed class Notification
{
    public Guid Id { get; init; }
    public Guid ReaderId { get; init; }
    public NotificationKind Kind { get; init; }
    public required string Message { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ReadAt { get; set; }
    public DeliveryStatus Status { get; set; }
}

public sealed class DeliveryAttempt
{
    public Guid Id { get; init; }
    public Guid NotificationId { get; init; }
    public DateTime AttemptedAt { get; init; }
    public DeliveryStatus Result { get; init; }
    public string Channel { get; init; } = "inApp";
}

public sealed class Preferences
{
    public Guid ReaderId { get; init; }
    public bool ReturnReminders { get; set; } = true;
    public bool Reservations { get; set; } = true;
    public bool Fines { get; set; } = true;
    public bool Payments { get; set; } = true;

    public bool Allows(NotificationKind kind) => kind switch
    {
        NotificationKind.ReturnReminder => ReturnReminders,
        NotificationKind.ReservationReady => Reservations,
        NotificationKind.FineCharged => Fines,
        NotificationKind.PaymentSucceeded or NotificationKind.PaymentFailed => Payments,
        NotificationKind.LoanIssued or NotificationKind.BookApproved => true,
        _ => false
    };
}

public record PreferencesForm(bool? ReturnReminders, bool? Reservations, bool? Fines, bool? Payments);

public sealed class DeliveryJob(NotificationsDb db, TimeProvider clock) : IRecurringJob
{
    public async Task Run(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var transaction = await db.Write(ct);
        var pending = await db.Notifications.Where(item => item.Status == DeliveryStatus.Pending)
            .OrderBy(item => item.CreatedAt).Take(100).ToListAsync(ct);

        foreach (var item in pending)
        {
            var prefs = await db.Preferences.FindAsync([item.ReaderId], ct);
            item.Status = prefs?.Allows(item.Kind) == false ? DeliveryStatus.Suppressed : DeliveryStatus.Delivered;
            db.Attempts.Add(new DeliveryAttempt
            {
                Id = Guid.NewGuid(), NotificationId = item.Id, AttemptedAt = now, Result = item.Status
            });
        }
        await db.Commit(transaction, ct);
    }
}
