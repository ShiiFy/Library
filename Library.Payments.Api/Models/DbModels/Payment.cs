namespace Library.Payments.Api.Models.DbModels;

// Сохраняемая заявка на погашение одного штрафа.
public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid IdempotencyKey { get; set; }
    public string Method { get; set; } = "Cash";
    public Guid FineId { get; set; }
    public Guid ReaderId { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = "PendingSettlement";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
