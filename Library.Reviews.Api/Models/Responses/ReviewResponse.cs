
namespace Library.Reviews.Api.Models.Responses
{
    public record ReviewResponse(Guid Id, Guid BookId, Guid ReaderId, int Rating, string Text, DateTime CreatedAtUtc); public record PagedResponse<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
}


