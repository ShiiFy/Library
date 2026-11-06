using Library.Common;
using Microsoft.EntityFrameworkCore;

namespace Library.Reservations;

public sealed class ReservationsDb(DbContextOptions<ReservationsDb> options) : ServiceDb(options)
{
    public DbSet<Reservation> Reservations => Set<Reservation>();

    public IQueryable<Reservation> Active(DateTime now) =>
        Reservations.Where(item => item.Status == ReservationStatus.Waiting ||
            (item.Status == ReservationStatus.Ready && item.PickupBy > now));

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Reservation>().HasIndex(item => new { item.BookId, item.Status, item.QueueNumber });
}

public enum ReservationStatus { Waiting, Ready, Collected, Cancelled, Expired }

public sealed class Reservation
{
    public Guid Id { get; init; }
    public Guid BookId { get; init; }
    public Guid ReaderId { get; init; }
    public long QueueNumber { get; init; }
    public DateTime CreatedAt { get; init; }
    public Guid? CopyId { get; set; }
    public DateTime? PickupBy { get; set; }
    public ReservationStatus Status { get; set; }
}

public record ReserveForm(Guid Id, Guid BookId);
public record OfferForm(Guid CopyId);
public record OfferResult(Guid? ReservationId);

public sealed class ReservationQueue(ReservationsDb db, IConfiguration config, TimeProvider clock, InventoryClient inventory) : IRecurringJob
{
    public async Task<Guid?> Assign(Guid bookId, Guid copyId, DateTime now, CancellationToken ct)
    {
        var current = await db.Reservations.FirstOrDefaultAsync(
            item => item.CopyId == copyId && item.Status == ReservationStatus.Ready, ct);
        if (current?.Status == ReservationStatus.Ready)
        {
            if (current.PickupBy > now)
                return current.Id;
            await inventory.Change(copyId, current.Id, "release", ct);
            current.Status = ReservationStatus.Expired;
        }

        var head = await db.Reservations.Where(item => item.BookId == bookId && item.Status == ReservationStatus.Waiting)
            .OrderBy(item => item.QueueNumber).FirstOrDefaultAsync(ct);
        if (head is null)
            return null;

        var seconds = Math.Clamp(config.GetValue("Reservations:PickupSeconds", 2 * 86400), 1, 30 * 86400);
        await inventory.Change(copyId, head.Id, "reserve", ct);
        head.Status = ReservationStatus.Ready;
        head.CopyId = copyId;
        head.PickupBy = now.AddSeconds(seconds);
        db.Notify(head.ReaderId, NotificationKind.ReservationReady,
            $"Your reservation {head.Id} is ready until {head.PickupBy:yyyy-MM-dd HH:mm:ss} UTC.", now);
        return head.Id;
    }

    public async Task Run(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var transaction = await db.Write(ct);
        var expired = await db.Reservations.Where(item => item.Status == ReservationStatus.Ready && item.PickupBy <= now)
            .OrderBy(item => item.PickupBy).Take(100).ToListAsync(ct);
        foreach (var item in expired)
        {
            await inventory.Change(item.CopyId!.Value, item.Id, "release", ct);
            item.Status = ReservationStatus.Expired;
            await db.SaveChangesAsync(ct);
            await Assign(item.BookId, item.CopyId!.Value, now, ct);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }
}

