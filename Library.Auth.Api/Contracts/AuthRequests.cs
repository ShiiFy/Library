using System.ComponentModel.DataAnnotations;
namespace Library.Auth.Api.Contracts
{
    public class RegisterRequest
    {
        [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = ""; [Required, StringLength(200, MinimumLength = 2)] public string FullName { get; set; } = ""; [Required, StringLength(128, MinimumLength = 12)] public string Password { get; set; } = "";
    }
    public class LoginRequest
    {
        [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = ""; [Required, StringLength(128)] public string Password { get; set; } = ""; [StringLength(200)] public string Device { get; set; } = "";
    }
    public class RefreshRequest
    {
        [Required, StringLength(200)] public string RefreshToken { get; set; } = "";
    }
    public class ChangePasswordRequest
    {
        [Required, StringLength(128)] public string CurrentPassword { get; set; } = ""; [Required, StringLength(128, MinimumLength = 12)] public string NewPassword { get; set; } = "";
    }
}
