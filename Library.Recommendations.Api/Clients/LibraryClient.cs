using Library.Recommendations.Api.Infrastructure;
namespace Library.Recommendations.Api.Clients
{
    public class LibraryClient(IHttpClientFactory factory)
    {
        public async Task<List<Guid>> LoanHistoryAsync(Guid readerId, CancellationToken ct)
        {
            using var response=await factory.CreateClient("Loans").GetAsync($"/internal/loans/readers/{readerId}/history",ct);
            if(!response.IsSuccessStatusCode)throw new ApiException(503,"История выдач недоступна.");
            return await response.Content.ReadFromJsonAsync<List<Guid>>(ct)??new List<Guid>();
        }
        public async Task ReaderAsync(Guid id, CancellationToken ct)
        {
            if (id == Guid.Empty)
                throw new ApiException(400, "ReaderId обязателен.");
            using var r = await factory.CreateClient("Readers").GetAsync($"api/readers/{id}", ct);
            if (r.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new ApiException(404, "Читатель не найден.");
            if (!r.IsSuccessStatusCode)
                throw new ApiException(503, "Readers недоступен.");
        }
        public async Task VerifyBookAsync(Guid id, CancellationToken ct)
        {
            using var response = await factory.CreateClient("Catalog").GetAsync($"api/books/{id}", ct);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new ApiException(404, "Книга не найдена.");
            if (!response.IsSuccessStatusCode)
                throw new ApiException(503, "Каталог недоступен.");
        }

        public async Task<List<T>> AllAsync<T>(string name, string route, CancellationToken ct)
        {
            var items = new List<T>();
            for (var page = 1; page <= 100; page++)
            {
                using var response = await factory.CreateClient(name).GetAsync($"api/{route}?page={page}&pageSize=100", ct);
                if (!response.IsSuccessStatusCode)
                    throw new ApiException(503, $"{name} недоступен.");
                var data = await response.Content.ReadFromJsonAsync<Page<T>>(ct) ?? throw new ApiException(502, "Пустой ответ зависимости.");
                items.AddRange(data.Items);
                if (items.Count >= data.TotalCount)
                    return items;
                if (data.Items.Count == 0)
                    throw new ApiException(502, "Нарушена пагинация зависимости.");
            }
            throw new ApiException(503, "Превышен лимит 10000 записей; требуется индекс рекомендаций.");
        }
        public record Page<T>(List<T> Items, int TotalCount);
        public record Book(Guid Id, string Title, string Author, string? Genre);
        public record Review(Guid BookId, Guid ReaderId, int Rating);
    }
}


