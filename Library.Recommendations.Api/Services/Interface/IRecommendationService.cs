using Library.Recommendations.Api.Contracts;
using Library.Recommendations.Api.Models.Responses;
namespace Library.Recommendations.Api.Services.Interface
{
    public interface IRecommendationService
    {
        Task<PreferenceResponse> SetAsync(Guid readerId, SetPreferenceRequest request, CancellationToken ct);
        Task<PreferenceResponse> GetPreferenceAsync(Guid readerId, CancellationToken ct);
        Task SelectBookAsync(Guid readerId, Guid bookId, CancellationToken ct);
        Task<IReadOnlyList<RecommendationResponse>> GetAsync(Guid readerId, int limit, CancellationToken ct);
    }
}
