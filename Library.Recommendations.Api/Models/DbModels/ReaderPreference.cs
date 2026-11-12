namespace Library.Recommendations.Api.Models.DbModels
{
    public class ReaderPreference
    {
        public Guid ReaderId
        {
            get; set;
        }
        public string PreferredAuthor { get; set; } = "";
        public Guid? LastSelectedBookId { get; set; }
    }
}
