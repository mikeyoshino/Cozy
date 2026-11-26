namespace Cozy.Api.Features.Identity;

using System.Security.Cryptography;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

/// <summary>Platform credentials are provisioned out of band; venue credentials never grant this role.</summary>
[ApiController]
public sealed class PlatformAdminAuthController(IRepository<User> users, ITokenService tokens, IConfiguration configuration) : ControllerBase
{
  [HttpPost("api/v1/admin/auth/login")]
  [AllowAnonymous]
  [EnableRateLimiting("platform-admin-login")]
  public async Task<IActionResult> Login(AdminLogin input, CancellationToken ct)
  {
    var phone = input.PhoneNumber?.Trim() ?? "";
    var user = await users.FindAsync(user => user.PhoneNumber == phone, ct);
    var configured = configuration.GetSection("PlatformAdmin:Credentials").GetChildren().FirstOrDefault(entry => entry["UserId"] == user?.Id.Value.ToString());
    if (user?.Role != UserRole.Admin || !VerifyPassword(input.Password, configured?["PasswordHash"]))
    {
      return Unauthorized(ApiResponse<object>.Fail(ApiError.From(CommonErrorCode.Unauthorized)));
    }

    return Ok(ApiResponse<VerifyOtpResponse>.Ok(new(tokens.CreateAccessToken(user), "", new(user.Id.Value, user.PhoneNumber, user.DisplayName, user.Role.ToString(), user.IsVerified))));
  }

  // Format: iterations.base64Salt.base64Hash. Generate using PBKDF2-SHA256, >= 210000 iterations.
  internal static bool VerifyPassword(string? password, string? encoded)
  {
    if (string.IsNullOrEmpty(password) || password.Length > 1024 || encoded is null)
    {
      return false;
    }

    var parts = encoded.Split('.');
    if (parts.Length != 3 || !int.TryParse(parts[0], out var iterations) || iterations is < 210000 or > 2000000)
    {
      return false;
    }

    try
    {
      var salt = Convert.FromBase64String(parts[1]);
      var expected = Convert.FromBase64String(parts[2]);
      if (salt.Length < 16 || expected.Length != 32)
      {
        return false;
      }

      var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
      return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
    catch (FormatException)
    {
      return false;
    }
  }

  public sealed record AdminLogin(string PhoneNumber, string Password);
}
