namespace Library.Payments.Api.Contracts;

// Клиент указывает штраф и ключ повтора; сумму получает сервер.
public class CreatePaymentRequest
{
    public Guid FineId { get; set; }
    public Guid IdempotencyKey { get; set; }
}
