namespace Cozy.Api.Identity;

using System.Security.Cryptography;
using Cozy.Contracts.Features.Identity.VerifyOtp;

public sealed class PlatformAdminLogin(IRepository<User> users, ITokenService tokens, IConfiguration configuration)
{
  public async Task<VerifyOtpResponse?> AuthenticateAsync(string? phoneNumber, string? password, CancellationToken ct)
  {
    var phone = phoneNumber?.Trim() ?? "";
    var user = await users.FindAsync(candidate => candidate.PhoneNumber == phone, ct);
    var configured = configuration.GetSection("PlatformAdmin:Credentials").GetChildren()
      .FirstOrDefault(entry => entry["UserId"] == user?.Id.Value.ToString());
    if (user?.Role != UserRole.Admin || !VerifyPassword(password, configured?["PasswordHash"]))
    {
      return null;
    }

    return new(tokens.CreateAccessToken(user), "",
      new(user.Id.Value, user.PhoneNumber, user.DisplayName, user.Role.ToString(), user.IsVerified));
  }

  // Format: iterations.base64Salt.base64Hash. Generate using PBKDF2-SHA256, >= 210000 iterations.
  private static bool VerifyPassword(string? password, string? encoded)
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
}
