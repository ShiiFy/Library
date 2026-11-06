using Library.Catalog.Api.Contracts;
using Library.Catalog.Api.Models.Responses;
namespace Library.Catalog.Api.Services.Interface
{
    public interface IBookService
    {
        Task<BookResponse?> UpdateAsync(Guid id, CreateBookRequest request, CancellationToken ct);
        Task<BookResponse> CreateAsync(CreateBookRequest request, CancellationToken ct); Task<BookResponse?> GetAsync(Guid id, CancellationToken ct); Task<PagedResponse<BookResponse>> ListAsync(int page, int pageSize, Guid? bookId, string? search, CancellationToken ct);
    }
}



