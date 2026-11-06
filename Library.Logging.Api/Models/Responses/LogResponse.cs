namespace Library.Logging.Api.Models.Responses
{
    public record LogResponse(Guid Id, string Service, string Level, string Message, string? RequestId, DateTime CreatedAtUtc); public record LogPage(IReadOnlyList<LogResponse> Items, int TotalCount, int Page, int PageSize);
}
