using System.ComponentModel.DataAnnotations;
namespace Library.Reviews.Api.Contracts
{
    public class CreateReviewRequest
    {
        public Guid BookId
        {
            get; set;
        }
        public Guid ReaderId
        {
            get; set;
        }
        [Range(1, 5)]
        public int Rating
        {
            get; set;
        }
        [Required, StringLength(2000)] public string Text { get; set; } = "";
    }
}


