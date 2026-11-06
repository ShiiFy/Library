using Library.Reviews.Api.Contracts;
using Library.Reviews.Api.Models.Responses;
namespace Library.Reviews.Api.Services.Interface
{
    public interface IReviewService
    {
        Task<ReviewResponse?> UpdateAsync(Guid id, UpdateReviewRequest request, CancellationToken ct);
        Task<bool> DeleteAsync(Guid id, CancellationToken ct);
        Task<RatingResponse> RatingAsync(Guid bookId, CancellationToken ct);
        Task<ReviewResponse> CreateAsync(CreateReviewRequest request, CancellationToken ct); Task<ReviewResponse?> GetAsync(Guid id, CancellationToken ct); Task<PagedResponse<ReviewResponse>> ListAsync(int page, int pageSize, Guid? bookId, string? search, CancellationToken ct);
    }
}



