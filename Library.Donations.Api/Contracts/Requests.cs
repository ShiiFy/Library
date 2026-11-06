using System.ComponentModel.DataAnnotations;
namespace Library.Donations.Api.Contracts
{
    public class CreateDonationRequest
    {
        public Guid ReaderId
        {
            get; set;
        }
        public Guid? DemandId
        {
            get; set;
        }
        [Required, StringLength(300)] public string Title { get; set; } = "";
        [Required, StringLength(200)] public string Author { get; set; } = "";
        [RegularExpression(@"\d{13}")]
        public string? Isbn
        {
            get; set;
        }
        [Required, StringLength(1000)] public string Condition { get; set; } = "";
    }
    public class CreateDemandRequest
    {
        [Required, StringLength(300)] public string Title { get; set; } = "";
        [Required, StringLength(200)] public string Author { get; set; } = "";
        [RegularExpression(@"\d{13}")]
        public string? Isbn
        {
            get; set;
        }
        [Range(1, 100000)] public int InterestedCount { get; set; } = 1;
        [StringLength(1000)] public string Note { get; set; } = "";
    }
    public class ApproveDonationRequest
    {
        public Guid BookId
        {
            get; set;
        }
    }
    public class RejectDonationRequest
    {
        [Required, StringLength(1000)] public string Reason { get; set; } = "";
    }
    public class UpdateDemandRequest
    {
        [Range(1, 100000)]
        public int InterestedCount
        {
            get; set;
        }
        public bool IsOpen
        {
            get; set;
        }
    }
}
