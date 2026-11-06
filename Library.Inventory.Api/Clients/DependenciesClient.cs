using Library.Inventory.Api.Infrastructure;
namespace Library.Inventory.Api.Clients
{
    public class DependenciesClient(IHttpClientFactory factory)
    {
        public async Task RequireAsync(string service, string resource, Guid id, CancellationToken ct)
        {
            if (id == Guid.Empty)
                throw new ApiException(400, "Идентификатор обязателен.");
            using var response = await factory.CreateClient(service).GetAsync($"api/{resource}/{id}", ct);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new ApiException(404, $"{resource}: объект не найден.");
            if (!response.IsSuccessStatusCode)
                throw new ApiException(503, "Зависимый сервис недоступен.");
        }
    }
}


