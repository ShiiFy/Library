namespace Library.Donations.Api.Models.DbModels
{
    public class Donation
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid ReaderId
        {
            get; set;
        }
        public Guid? DemandId
        {
            get; set;
        }
        public string Title { get; set; } = "";
        public string Author { get; set; } = "";
        public string? Isbn
        {
            get; set;
        }
        public string Condition { get; set; } = "";
        public string Status { get; set; } = "Pending";
        public Guid? BookId
        {
            get; set;
        }
        public Guid? CopyId
        {
            get; set;
        }
        public string? RejectionReason
        {
            get; set;
        }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? ReceivedAtUtc
        {
            get; set;
        }
    }
}
