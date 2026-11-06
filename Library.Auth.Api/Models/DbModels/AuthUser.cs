namespace Library.Auth.Api.Models.DbModels
{
    public class AuthUser
    {
        public Guid Id { get; set; } = Guid.NewGuid(); public string Email { get; set; } = ""; public string FullName { get; set; } = ""; public string PasswordHash { get; set; } = ""; public string Role { get; set; } = "Reader"; public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
    public class UserSession
    {
        public Guid Id { get; set; } = Guid.NewGuid(); public Guid UserId
        {
            get; set;
        }
        public string RefreshHash { get; set; } = ""; public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow; public DateTime ExpiresAtUtc
        {
            get; set;
        }
        public DateTime? RevokedAtUtc
        {
            get; set;
        }
        public string Device { get; set; } = "";
    }
}
