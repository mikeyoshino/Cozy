namespace Cozy.Infrastructure.Features.Identity;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

public sealed class IdentityUserPasswordHasher : IUserPasswordHasher
{
  private readonly object _context = new();
  private readonly PasswordHasher<object> _hasher = new(Options.Create(new PasswordHasherOptions
  {
    CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
    IterationCount = 210000
  }));

  public IdentityUserPasswordHasher() => DummyHash = Hash(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)));

  public string DummyHash { get; }

  public string Hash(string password) => _hasher.HashPassword(_context, password);

  public PasswordCheck Verify(string encodedHash, string password) =>
    _hasher.VerifyHashedPassword(_context, encodedHash, password) switch
    {
      PasswordVerificationResult.Success => PasswordCheck.Success,
      PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.NeedsRehash,
      _ => PasswordCheck.Failed
    };
}
