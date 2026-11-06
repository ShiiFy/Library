namespace Library.Readers.Api.Models.Responses
{
    public class ReaderResponse
    {
        public Guid Id { get; set; }

        public string FullName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string LibraryCardNumber { get; set; } = string.Empty;

        public bool IsBlocked { get; set; }

        public DateTime CreatedAtUtc { get; set; }
    }
}
