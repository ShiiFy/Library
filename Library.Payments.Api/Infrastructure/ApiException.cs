namespace Library.Payments.Api.Infrastructure;

// Ожидаемая ошибка операции с безопасным текстом для клиента.
public class ApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
