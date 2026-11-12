using Library.Donations.Api.Infrastructure;
namespace Library.Donations.Api.Clients
{
    public class DependenciesClient(IHttpClientFactory factory)
    {
        public async Task RequireReaderAsync(Guid id, CancellationToken ct)
        {
            if (id == Guid.Empty)
                throw new ApiException(400, "Укажите читателя.");
            using var response = await factory.CreateClient("Readers").GetAsync($"api/readers/{id}", ct);
            Check(response);
        }
        public async Task<BookSnapshot> GetBookAsync(Guid id, CancellationToken ct)
        {
            if (id == Guid.Empty)
                throw new ApiException(400, "Укажите книгу каталога.");
            using var response = await factory.CreateClient("Catalog").GetAsync($"api/books/{id}", ct);
            Check(response);
            var book = await response.Content.ReadFromJsonAsync<BookSnapshot>(ct);
            if (book == null || book.Id != id)
                throw new ApiException(502, "Некорректный ответ каталога.");
            return book;
        }
        public async Task<BookSnapshot?> FindEditionAsync(string isbn, CancellationToken ct)
        {
            var catalog = factory.CreateClient("Catalog");
            for (int page = 1; ; page++)
            {
                using var response = await catalog.GetAsync($"api/books?page={page}&pageSize=100", ct);
                Check(response);
                var data = await response.Content.ReadFromJsonAsync<BookPage>(ct) ?? throw new ApiException(502, "Нет ответа каталога.");
                var match = data.Items.FirstOrDefault(x => x.Isbn == isbn);
                if (match != null || page * 100 >= data.TotalCount) return match;
            }
        }
        private record BookPage(List<BookSnapshot> Items, int TotalCount);
        public async Task<BookSnapshot> EnsureEditionAsync(string title, string author, string? isbn, CancellationToken ct)
        {
            if (isbn == null) throw new ApiException(400, "Для нового издания нужен ISBN.");
            var existing = await FindEditionAsync(isbn, ct);
            if (existing != null) return existing;
            using var response = await factory.CreateClient("Catalog").PostAsJsonAsync("api/books", new { title, author, isbn }, ct);
            if (response.StatusCode == System.Net.HttpStatusCode.Conflict && await FindEditionAsync(isbn, ct) is {} concurrent)
                return concurrent;
            Check(response);
            return await response.Content.ReadFromJsonAsync<BookSnapshot>(ct) ?? throw new ApiException(502, "Нет ответа каталога.");
        }
        public async Task<Guid> ReceiveCopyAsync(Guid donationId, Guid bookId, CancellationToken ct)
        {
            using var response = await factory.CreateClient("Inventory").PutAsJsonAsync($"api/copies/{donationId}", new
            {
                BookId = bookId,
                InventoryNumber = $"DON-{donationId:N}"
            }, ct);
            if (!response.IsSuccessStatusCode)
                throw new ApiException(503, "Не удалось зарегистрировать экземпляр. Повторите приём с тем же ID заявки.");
            var copy = await response.Content.ReadFromJsonAsync<CopySnapshot>(ct);
            if (copy == null || copy.Id != donationId || copy.BookId != bookId)
                throw new ApiException(502, "Некорректный ответ фонда.");
            return copy.Id;
        }
        private static void Check(HttpResponseMessage response)
        {
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new ApiException(404, "Связанный объект не найден.");
            if (!response.IsSuccessStatusCode)
                throw new ApiException(503, "Связанный сервис недоступен.");
        }
        public record BookSnapshot(Guid Id, string Title, string Author, string Isbn);
        public record CopySnapshot(Guid Id, Guid BookId);
    }
}
