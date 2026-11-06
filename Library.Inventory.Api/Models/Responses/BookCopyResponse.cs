
namespace Library.Inventory.Api.Models.Responses
{
    public record BookCopyResponse(Guid Id, Guid BookId, string InventoryNumber, string Status, Guid? OperationId, DateTime CreatedAtUtc); public record PagedResponse<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
}


