using System.Text.Json.Serialization;
using Library.Common;
using Microsoft.EntityFrameworkCore;

namespace Library.Loans;

public sealed class LoansDb(DbContextOptions<LoansDb> options) : ServiceDb(options)
{
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<Renewal> Renewals => Set<Renewal>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Loan>().HasIndex(loan => new { loan.ReaderId, loan.Status });
        modelBuilder.Entity<Loan>().HasIndex(loan => loan.CopyId);
        modelBuilder.Entity<Loan>().HasIndex(loan => loan.ReservationId).IsUnique();
    }
}

public enum LoanStatus { Active, Returned, Lost }

public sealed class Loan
{
    public Guid Id { get; init; }
    public Guid ReaderId { get; init; }
    public Guid BookId { get; init; }
    public Guid CopyId { get; init; }
    public Guid? ReservationId { get; init; }
    public DateTime IssuedAt { get; init; }
    public DateTime DueAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public int RenewalCount { get; set; }
    public LoanStatus Status { get; set; }
    [JsonIgnore] public Guid? CollectionMessageId { get; set; }
    [JsonIgnore] public Guid? ReleaseMessageId { get; set; }
    [JsonIgnore] public DateTime? RemindedDueAt { get; set; }
}

public sealed class Renewal
{
    public Guid Id { get; init; }
    public Guid LoanId { get; init; }
}

public record IssueForm(Guid Id, Guid ReaderId, Guid BookId, Guid CopyId);
public record RenewForm(Guid RequestId);

public static class LoanTiming
{
    public static TimeSpan Duration(IConfiguration config) =>
        TimeSpan.FromSeconds(Math.Clamp(config.GetValue("Loans:DurationSeconds", 14 * 86400), 1, 365 * 86400));
}

public sealed class ReminderJob(LoansDb db, IConfiguration config, TimeProvider clock) : IRecurringJob
{
    public async Task Run(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var until = now.AddSeconds(Math.Clamp(config.GetValue("Loans:ReminderLeadSeconds", 86400), 1, 30 * 86400));
        await using var transaction = await db.Write(ct);
        var due = await db.Loans.Where(loan => loan.Status == LoanStatus.Active && loan.DueAt > now &&
            loan.DueAt <= until && loan.RemindedDueAt != loan.DueAt).Take(100).ToListAsync(ct);
        foreach (var loan in due)
        {
            loan.RemindedDueAt = loan.DueAt;
            db.Notify(loan.ReaderId, NotificationKind.ReturnReminder,
                $"Loan {loan.Id} is due at {loan.DueAt:yyyy-MM-dd HH:mm:ss} UTC.", now);
        }
        await db.Commit(transaction, ct);
    }
}
