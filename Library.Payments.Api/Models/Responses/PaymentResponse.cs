namespace Library.Payments.Api.Models.Responses;

// Представление платежа для API без передачи сущности EF Core.
public record PaymentResponse(Guid Id, Guid FineId, Guid ReaderId,
    decimal Amount, string Status, DateTime CreatedAtUtc, string Method);
