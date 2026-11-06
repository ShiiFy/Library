namespace Library.Reviews.Api.Models.Responses
{
    public record RatingResponse(Guid BookId, int Count, double? AverageRating);
}
