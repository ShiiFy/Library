namespace Library.Logging.Api.Models.DbModels
{
    public class LogEntry
    {
        public Guid Id
        {
            get; set;
        }
        public string Service { get; set; } = ""; public string Level { get; set; } = ""; public string Message { get; set; } = ""; public string? RequestId
        {
            get; set;
        }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
