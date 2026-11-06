using System.ComponentModel.DataAnnotations;
namespace Library.Reviews.Api.Contracts
{
    public class UpdateReviewRequest
    {
        [Range(1, 5)]
        public int Rating
        {
            get; set;
        }
        [Required, StringLength(2000)] public string Text { get; set; } = "";
    }
}
