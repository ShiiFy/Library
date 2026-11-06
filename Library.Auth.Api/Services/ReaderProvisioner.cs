using Library.Auth.Api.Models.DbModels;
using Library.Auth.Api.Infrastructure;
namespace Library.Auth.Api.Services
{
    public class ReaderProvisioner(HttpClient http, IConfiguration config)
    {
        public async Task EnsureAsync(AuthUser user, CancellationToken ct)
        {
            var key = config["Internal:ProvisioningKey"];
            if (string.IsNullOrEmpty(key) || key.Length < 32)
                throw new ApiException(503, "Настройте ключ связи с Readers.");
            using var request = new HttpRequestMessage(HttpMethod.Put, $"internal/readers/{user.Id}") { Content = JsonContent.Create(new { FullName = user.FullName, Email = user.Email }) };
            request.Headers.Add("X-Provisioning-Key", key);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new ApiException(503, "Не удалось подготовить профиль читателя. Повторите вход после восстановления Readers.");
        }
    }
}
