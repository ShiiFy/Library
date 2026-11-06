using Library.Donations.Api.Contracts;
using Library.Donations.Api.Models.Responses;
namespace Library.Donations.Api.Services.Interface
{
    public interface IDonationService
    {
        Task<DonationResponse> CreateAsync(CreateDonationRequest r, CancellationToken ct);
        Task<DonationResponse> GetAsync(Guid id, CancellationToken ct);
        Task<PagedResponse<DonationResponse>> ListAsync(int page, int pageSize, Guid? readerId, Guid? demandId, CancellationToken ct);
        Task<DonationResponse> ApproveAsync(Guid id, ApproveDonationRequest r, CancellationToken ct);
        Task<DonationResponse> RejectAsync(Guid id, RejectDonationRequest r, CancellationToken ct);
        Task<DonationResponse> ReceiveAsync(Guid id, CancellationToken ct);
        Task<DemandResponse> CreateDemandAsync(CreateDemandRequest r, CancellationToken ct);
        Task<DemandResponse> GetDemandAsync(Guid id, CancellationToken ct);
        Task<PagedResponse<DemandResponse>> ListDemandsAsync(int page, int pageSize, bool? isOpen, CancellationToken ct);
        Task<DemandResponse> UpdateDemandAsync(Guid id, UpdateDemandRequest r, CancellationToken ct);
    }
}
