namespace Library.Recommendations.Api.Models.Responses
{
    public record RecommendationResponse(Guid BookId, string Title, string Author, double Score, string Reason, string? Genre);
    public record PreferenceResponse(Guid ReaderId, string PreferredAuthor);
}
