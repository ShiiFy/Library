
namespace Library.Catalog.Api.Models.DbModels
{
    public class Book
    {
        public string? Genre { get; set; }
        public Guid Id { get; set; } = Guid.NewGuid(); public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public string Title { get; set; } = ""; public string Author { get; set; } = ""; public string Isbn { get; set; } = "";
    }
}


