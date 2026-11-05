namespace Library.Readers.Api.Models.DbModels
{
    public class Reader
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string FullName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string LibraryCardNumber { get; set; } = string.Empty;

        public bool IsBlocked { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
