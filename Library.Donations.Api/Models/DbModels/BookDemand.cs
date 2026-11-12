namespace Library.Donations.Api.Models.DbModels
{
    public class BookDemand
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Title { get; set; } = "";
        public string Author { get; set; } = "";
        public string? Isbn
        {
            get; set;
        }
        public int InterestedCount
        {
            get; set;
        }
        public string Note { get; set; } = "";
        public Guid? RequesterId { get; set; }
        public bool PendingReview { get; set; }
        public bool IsOpen { get; set; } = true;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
