using Library.Auth.Api.Contracts;
using Library.Auth.Api.Models.DbModels;
using Library.Auth.Api.Models.Responses;
using Library.Auth.Api.Data;
using Library.Auth.Api.Infrastructure;
using Library.Auth.Api.Services.Interface;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;
using System.Data;
namespace Library.Auth.Api.Services
{
    public class AuthService(AuthDbContext db, IPasswordHasher<AuthUser> passwords, TokenService tokens, ReaderProvisioner readers) : IAuthService
    {
        private static void Validate(object r) => Validator.ValidateObject(r, new ValidationContext(r), true);
        private async Task LockUser(Guid id, CancellationToken ct)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM users WHERE \"Id\"={id} FOR UPDATE", ct);
        }
        public async Task<UserResponse> RegisterAsync(RegisterRequest r, CancellationToken ct)
        {
            Validate(r);
            var user = new AuthUser { Email = r.Email.Trim().ToUpperInvariant(), FullName = r.FullName.Trim() };
            if (user.FullName.Length < 2)
                throw new ApiException(400, "Укажите имя.");
            user.PasswordHash = passwords.HashPassword(user, r.Password);
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            await readers.EnsureAsync(user, ct);
            return Map(user);
        }
        public async Task<AuthResponse> LoginAsync(LoginRequest r, CancellationToken ct)
        {
            Validate(r);
            var email = r.Email.Trim().ToUpperInvariant();
            var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email, ct);
            if (user == null)
                throw new ApiException(401, "Неверный email или пароль.");
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await LockUser(user.Id, ct);
            await db.Entry(user).ReloadAsync(ct);
            var result = passwords.VerifyHashedPassword(user, user.PasswordHash, r.Password);
            if (result == PasswordVerificationResult.Failed)
                throw new ApiException(401, "Неверный email или пароль.");
            if (result == PasswordVerificationResult.SuccessRehashNeeded)
                user.PasswordHash = passwords.HashPassword(user, r.Password);
            await readers.EnsureAsync(user, ct);
            var refresh = TokenService.NewRefresh();
            var now = DateTime.UtcNow;
            var session = r.Device.StartsWith("browser:", StringComparison.Ordinal)
                ? await db.Sessions.Where(x => x.UserId == user.Id && x.Device == r.Device
                    && x.RevokedAtUtc == null && x.ExpiresAtUtc > now)
                    .OrderByDescending(x => x.CreatedAtUtc).FirstOrDefaultAsync(ct)
                : null;
            if (session == null)
            {
                session = new UserSession { UserId = user.Id, Device = r.Device, ExpiresAtUtc = now.AddDays(30) };
                db.Sessions.Add(session);
            }
            session.RefreshHash = TokenService.Hash(refresh);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return tokens.Issue(user, session, refresh);
        }
        public async Task<AuthResponse> RefreshAsync(RefreshRequest r, CancellationToken ct)
        {
            Validate(r);
            var hash = TokenService.Hash(r.RefreshToken);
            var session = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(x => x.RefreshHash == hash, ct);
            if (session == null)
                throw new ApiException(401, "Недействительный refresh-токен.");
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await LockUser(session.UserId, ct);
            var refresh = TokenService.NewRefresh();
            var nextHash = TokenService.Hash(refresh);
            var now = DateTime.UtcNow;
            var changed = await db.Sessions.Where(x => x.Id == session.Id && x.RefreshHash == hash && x.RevokedAtUtc == null && x.ExpiresAtUtc > now).ExecuteUpdateAsync(s => s.SetProperty(x => x.RefreshHash, nextHash), ct);
            if (changed != 1)
                throw new ApiException(401, "Refresh-токен истёк, отозван или уже использован.");
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == session.UserId, ct);
            await tx.CommitAsync(ct);
            return tokens.Issue(user, session, refresh);
        }
        public async Task<UserResponse> MeAsync(Guid userId, CancellationToken ct) => Map(await db.Users.AsNoTracking().SingleAsync(x => x.Id == userId, ct));
        public async Task<IReadOnlyList<SessionResponse>> SessionsAsync(Guid userId, Guid current, CancellationToken ct)
        {
            var now = DateTime.UtcNow;
            return await db.Sessions.AsNoTracking().Where(x => x.UserId == userId && x.RevokedAtUtc == null && x.ExpiresAtUtc > now).OrderByDescending(x => x.CreatedAtUtc).Select(x => new SessionResponse(x.Id, x.Device, x.CreatedAtUtc, x.ExpiresAtUtc, x.Id == current)).ToListAsync(ct);
        }
        public async Task RevokeAsync(Guid userId, Guid? sessionId, CancellationToken ct)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await LockUser(userId, ct);
            var q = db.Sessions.Where(x => x.UserId == userId && x.RevokedAtUtc == null);
            if (sessionId.HasValue)
                q = q.Where(x => x.Id == sessionId);
            await q.ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAtUtc, (DateTime?)DateTime.UtcNow), ct);
            await tx.CommitAsync(ct);
        }
        public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest r, CancellationToken ct)
        {
            Validate(r);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await LockUser(userId, ct);
            var user = await db.Users.SingleAsync(x => x.Id == userId, ct);
            if (passwords.VerifyHashedPassword(user, user.PasswordHash, r.CurrentPassword) == PasswordVerificationResult.Failed)
                throw new ApiException(401, "Неверный пароль.");
            user.PasswordHash = passwords.HashPassword(user, r.NewPassword);
            await db.SaveChangesAsync(ct);
            await db.Sessions.Where(x => x.UserId == userId && x.RevokedAtUtc == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAtUtc, (DateTime?)DateTime.UtcNow), ct);
            await tx.CommitAsync(ct);
        }
        private static UserResponse Map(AuthUser x) => new(x.Id, x.Email, x.FullName, x.Role);
    }
}

