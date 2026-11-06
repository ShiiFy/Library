using Library.Readers.Api.Contracts;
using Library.Readers.Api.Models.Responses;

namespace Library.Readers.Api.Services.Interface
{
    public interface IReaderService
    {
        Task<ReaderResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken);

        Task<ReaderResponse> CreateAsync(
            CreateReaderRequest request,
            CancellationToken cancellationToken);

        Task<ReaderResponse?> UpdateAsync(
            Guid id,
            UpdateReaderRequest request,
            CancellationToken cancellationToken);

        Task<PagedResponse<ReaderResponse>> GetListAsync(
            GetReadersRequest request,
            CancellationToken cancellationToken);

        Task<ReaderResponse?> SetBlockedAsync(
            Guid id,
            bool isBlocked,
            CancellationToken cancellationToken);
    }
}
