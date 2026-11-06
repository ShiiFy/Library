using Library.Common;
using Microsoft.EntityFrameworkCore;

namespace Library.Fines;

public sealed class FinesDb(DbContextOptions<FinesDb> options) : ServiceDb(options)
{
    public DbSet<Fine> Fines => Set<Fine>();
    public DbSet<FineRules> Rules => Set<FineRules>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Fine>().HasIndex(fine => fine.LoanId).IsUnique();
}

public enum FineStatus { Outstanding, Cancelled, Paid }

public sealed class Fine
{
    public Guid Id { get; init; }
    public Guid LoanId { get; init; }
    public Guid ReaderId { get; init; }
    public int AmountMinor { get; init; }
    public string Currency { get; init; } = "MDL";
    public int LateDays { get; init; }
    public bool Lost { get; init; }
    public DateTime CreatedAt { get; init; }
    public FineStatus Status { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? CancelReason { get; set; }
    public Guid? PaymentId { get; set; }
}

public sealed class FineRules
{
    public int Id { get; init; } = 1;
    public int DailyMinor { get; set; } = 500;
    public int LostMinor { get; set; } = 20_000;
    public int MaxMinor { get; set; } = 50_000;
}

public record RulesForm(int? DailyMinor, int? LostMinor, int? MaxMinor);
public record CancelFine(string? Reason);
