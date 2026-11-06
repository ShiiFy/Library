namespace Library.Auth.Api.Models.Responses
{
    public record AuthResponse(string AccessToken, string RefreshToken, DateTime AccessExpiresAtUtc, DateTime SessionExpiresAtUtc, Guid UserId, Guid SessionId);
    public record UserResponse(Guid Id, string Email, string FullName, string Role);
    public record SessionResponse(Guid Id, string Device, DateTime CreatedAtUtc, DateTime ExpiresAtUtc, bool IsCurrent);
}
