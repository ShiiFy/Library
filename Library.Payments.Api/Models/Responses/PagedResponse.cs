namespace Library.Payments.Api.Models.Responses;

// Страница результатов с общим количеством записей.
public record PagedResponse<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
