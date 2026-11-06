namespace Library.Donations.Api.Models.Responses
{
    public record DonationResponse(Guid Id, Guid ReaderId, Guid? DemandId, string Title, string Author, string? Isbn, string Condition, string Status, Guid? BookId, Guid? CopyId, string? RejectionReason, DateTime CreatedAtUtc, DateTime? ReceivedAtUtc);
    public class DemandResponse
    {
        public Guid Id
        {
            get; set;
        }
        public string Title { get; set; } = ""; public string Author { get; set; } = ""; public string? Isbn
        {
            get; set;
        }
        public int InterestedCount
        {
            get; set;
        }
        public string Note { get; set; } = ""; public bool IsOpen
        {
            get; set;
        }
        public int ReceivedCopies
        {
            get; set;
        }
        public DateTime CreatedAtUtc
        {
            get; set;
        }
    }
    public record PagedResponse<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
}

