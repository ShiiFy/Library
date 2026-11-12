
namespace Library.Catalog.Api.Models.Responses
{
    public record BookResponse(Guid Id, string Title, string Author, string Isbn, DateTime CreatedAtUtc, string? Genre);
    public record PagedResponse<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
}


