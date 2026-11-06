using Library.Auth.Api.Contracts;
using Library.Auth.Api.Models.Responses;
namespace Library.Auth.Api.Services.Interface
{
    public interface IAuthService
    {
        Task<UserResponse> RegisterAsync(RegisterRequest r, CancellationToken ct); Task<AuthResponse> LoginAsync(LoginRequest r, CancellationToken ct); Task<AuthResponse> RefreshAsync(RefreshRequest r, CancellationToken ct);
        Task<UserResponse> MeAsync(Guid userId, CancellationToken ct); Task<IReadOnlyList<SessionResponse>> SessionsAsync(Guid userId, Guid current, CancellationToken ct); Task RevokeAsync(Guid userId, Guid? sessionId, CancellationToken ct); Task ChangePasswordAsync(Guid userId, ChangePasswordRequest r, CancellationToken ct);
    }
}
