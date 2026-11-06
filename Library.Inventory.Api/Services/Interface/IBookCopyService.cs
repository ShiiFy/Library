using Library.Inventory.Api.Contracts;
using Library.Inventory.Api.Models.Responses;
namespace Library.Inventory.Api.Services.Interface
{
    public interface IBookCopyService
    {
        Task<BookCopyResponse> EnsureAsync(Guid id, CreateBookCopyRequest request, CancellationToken ct);
        Task<BookCopyResponse> CreateAsync(CreateBookCopyRequest request, CancellationToken ct); Task<BookCopyResponse?> GetAsync(Guid id, CancellationToken ct); Task<PagedResponse<BookCopyResponse>> ListAsync(int page, int pageSize, Guid? bookId, string? search, CancellationToken ct); Task<BookCopyResponse> StateAsync(Guid id, StateRequest request, CancellationToken ct);
    }
}



