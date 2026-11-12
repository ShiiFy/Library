using Library.Auth.Api.Contracts;
using Library.Auth.Api.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
namespace Library.Auth.Api.Controllers
{
    [ApiController, Route("api/auth"), Authorize]
    public class AuthController(IAuthService service) : ControllerBase
    {
        private Guid UserId => Guid.Parse(User.FindFirst("sub")!.Value); private Guid SessionId => Guid.Parse(User.FindFirst("sid")!.Value);
        [EnableRateLimiting("auth"), AllowAnonymous, HttpPost("register")] public async Task<IActionResult> Register(RegisterRequest r, CancellationToken ct) => StatusCode(201, await service.RegisterAsync(r, ct));
        [EnableRateLimiting("auth"), AllowAnonymous, HttpPost("login")] public async Task<IActionResult> Login(LoginRequest r, CancellationToken ct) {
            if (Guid.TryParse(Request.Headers["X-Library-Device"], out var browser))
                r.Device = "browser:" + browser;
            return Ok(await service.LoginAsync(r, ct));
        }
        [EnableRateLimiting("auth"), AllowAnonymous, HttpPost("refresh")] public async Task<IActionResult> Refresh(RefreshRequest r, CancellationToken ct) => Ok(await service.RefreshAsync(r, ct));
        [HttpGet("me")] public async Task<IActionResult> Me(CancellationToken ct) => Ok(await service.MeAsync(UserId, ct));
        [HttpGet("sessions")] public async Task<IActionResult> Sessions(CancellationToken ct) => Ok(await service.SessionsAsync(UserId, SessionId, ct));
        [HttpPost("logout")]
        public async Task<IActionResult> Logout(CancellationToken ct)
        {
            await service.RevokeAsync(UserId, SessionId, ct);
            return NoContent();
        }
        [HttpPost("logout-all")]
        public async Task<IActionResult> LogoutAll(CancellationToken ct)
        {
            await service.RevokeAsync(UserId, null, ct);
            return NoContent();
        }
        [HttpDelete("sessions/{id:guid}")]
        public async Task<IActionResult> Revoke(Guid id, CancellationToken ct)
        {
            await service.RevokeAsync(UserId, id, ct);
            return NoContent();
        }
        [HttpPost("change-password")]
        public async Task<IActionResult> Password(ChangePasswordRequest r, CancellationToken ct)
        {
            await service.ChangePasswordAsync(UserId, r, ct);
            return NoContent();
        }
    }
}

