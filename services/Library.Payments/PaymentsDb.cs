using Library.Common;
using Microsoft.EntityFrameworkCore;

namespace Library.Payments;

public sealed class PaymentsDb(DbContextOptions<PaymentsDb> options) : ServiceDb(options)
{
    public DbSet<Payment> Payments => Set<Payment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Payment>().HasIndex(payment => new { payment.FineId, payment.Status });
}

public enum PaymentStatus { Pending, Processing, Succeeded, Failed }

public sealed class Payment
{
    public Guid Id { get; init; }
    public Guid FineId { get; init; }
    public Guid ReaderId { get; init; }
    public int AmountMinor { get; init; }
    public string Currency { get; init; } = "";
    public DateTime CreatedAt { get; init; }
    public PaymentStatus Status { get; set; }
    public bool? Approved { get; set; }
    public string? FailureReason { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public record PaymentForm(Guid Id, Guid FineId);
public record PaymentResult(bool? Approved);
