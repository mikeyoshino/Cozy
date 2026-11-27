namespace Cozy.Infrastructure.Features.Identity;

public sealed class OtpCodeVerifier(IUserPasswordHasher hasher) : IOtpCodeVerifier
{
  public string Encode(string code) => hasher.Hash(code);
  public bool Matches(string encodedVerifier, string code) => hasher.Verify(encodedVerifier, code) != PasswordCheck.Failed;
}
