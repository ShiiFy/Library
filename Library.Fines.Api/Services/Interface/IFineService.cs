using Library.Fines.Api.Contracts;
using Library.Fines.Api.Models.Responses;

namespace Library.Fines.Api.Services.Interface
{
    public interface IFineService
    {
        Task<FineResponse> CreateAsync(
        CreateFineRequest request,
        CancellationToken cancellationToken);

        Task<FineResponse?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken);

        Task<FineResponse?> CancelAsync(
            Guid id,
            CancellationToken cancellationToken);

        Task<PagedResponse<FineResponse>> GetListAsync(
            GetFinesRequest request,
            CancellationToken cancellationToken);

        Task<ReaderDebtResponse> GetReaderDebtAsync(
            Guid readerId,
            CancellationToken cancellationToken);
        Task<bool> SettleAsync(
            Guid id,
            SettleFineRequest request,
            CancellationToken cancellationToken);
    }
}
