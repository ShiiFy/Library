
namespace Library.Reviews.Api.Models.DbModels
{
    public class Review
    {
        public Guid Id { get; set; } = Guid.NewGuid(); public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public Guid BookId
        {
            get; set;
        }
        public Guid ReaderId
        {
            get; set;
        }
        public int Rating
        {
            get; set;
        }
        public string Text { get; set; } = "";
    }
}


