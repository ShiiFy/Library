using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using Library.Auth.Api.Models.DbModels;
using Library.Auth.Api.Models.Responses;
namespace Library.Auth.Api.Services
{
    public class TokenService(IConfiguration config)
    {
        public static string NewRefresh() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        public AuthResponse Issue(AuthUser user, UserSession session, string refresh)
        {
            var now = DateTime.UtcNow;
            var expiry = now.AddMinutes(10);
            var claims = new[] { new Claim("sub", user.Id.ToString()), new Claim("sid", session.Id.ToString()), new Claim("jti", Guid.NewGuid().ToString()), new Claim("role", user.Role) };
            var token = new JwtSecurityToken(config["Jwt:Issuer"], config["Jwt:Audience"], claims, now, expiry, new SigningCredentials(new SymmetricSecurityKey(Convert.FromBase64String(config["Jwt:SigningKey"]!)), SecurityAlgorithms.HmacSha256));
            return new(new JwtSecurityTokenHandler().WriteToken(token), refresh, expiry, session.ExpiresAtUtc, user.Id, session.Id);
        }
    }
}
