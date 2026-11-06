using Library.Recommendations.Api.Contracts;
using Library.Recommendations.Api.Models.Responses;
namespace Library.Recommendations.Api.Services.Interface
{
    public interface IRecommendationService
    {
        Task<PreferenceResponse> SetAsync(Guid readerId, SetPreferenceRequest r, CancellationToken ct); Task<PreferenceResponse> GetPreferenceAsync(Guid readerId, CancellationToken ct); Task<IReadOnlyList<RecommendationResponse>> GetAsync(Guid readerId, int limit, CancellationToken ct);
    }
}
