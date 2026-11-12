using System.ComponentModel.DataAnnotations;
namespace Library.Catalog.Api.Contracts
{
    public class CreateBookRequest
    {
        [StringLength(80)]
        public string? Genre { get; set; }
        [Required, StringLength(300)] public string Title { get; set; } = ""; [Required, StringLength(200)] public string Author { get; set; } = ""; [Required, RegularExpression(@"\d{13}")] public string Isbn { get; set; } = "";
    }
}


