using System.ComponentModel.DataAnnotations;
namespace Library.Inventory.Api.Contracts
{
    public class CreateBookCopyRequest
    {
        public Guid BookId
        {
            get; set;
        }
        [Required, StringLength(100)] public string InventoryNumber { get; set; } = "";
    }
}


