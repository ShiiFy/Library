using System.Net;
using System.Text.Json;
using Library.Payments.Api.Infrastructure;

namespace Library.Payments.Api.Clients;

public class FinesClient(HttpClient httpClient)
{
    public async Task<FineSnapshot> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync($"api/fines/{id}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new ApiException(404, "Штраф не найден.");
        if (!response.IsSuccessStatusCode)
            throw new ApiException(503, "Сервис штрафов недоступен.");
        try
        {
            var fine = await response.Content.ReadFromJsonAsync<FineSnapshot>(cancellationToken);
            if (fine is null || fine.Id != id || fine.ReaderId == Guid.Empty ||
                fine.Amount <= 0 || decimal.Round(fine.Amount, 2) != fine.Amount ||
                fine.Amount > 1000000 || string.IsNullOrWhiteSpace(fine.Status))
                throw new ApiException(502, "Некорректный ответ сервиса штрафов.");
            return fine;
        }
        catch (JsonException)
        {
            throw new ApiException(502, "Некорректный ответ сервиса штрафов.");
        }
    }
    public async Task<bool> SettleAsync(Guid fineId,Guid paymentId, decimal amount,
                CancellationToken cancellationToken)
    {
        using var response = await httpClient.PutAsJsonAsync(
            $"api/fines/{fineId}/settlement",
            new
            {
                PaymentId = paymentId,
                Amount = amount
            },
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return true;
        }

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new ApiException(
                404,
                "Штраф для подтверждения платежа не найден.");
        }

        if ((int)response.StatusCode >= 500)
        {
            throw new ApiException(
                503,
                "Сервис штрафов не смог подтвердить погашение.");
        }

        throw new ApiException(
            502,
            "Неожиданный ответ сервиса штрафов при погашении.");
    }
}

public record FineSnapshot(Guid Id, Guid ReaderId, decimal Amount, string Status);
