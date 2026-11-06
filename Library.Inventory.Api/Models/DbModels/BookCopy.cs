
namespace Library.Inventory.Api.Models.DbModels
{
    public class BookCopy
    {
        public Guid Id { get; set; } = Guid.NewGuid(); public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public Guid BookId
        {
            get; set;
        }
        public string InventoryNumber { get; set; } = ""; public string Status { get; set; } = "Available"; public Guid? OperationId
        {
            get; set;
        }
    }
}


