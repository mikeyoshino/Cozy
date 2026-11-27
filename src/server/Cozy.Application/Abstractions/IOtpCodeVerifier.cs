namespace Cozy.Application.Abstractions;

public interface IOtpCodeVerifier
{
  string Encode(string code);
  bool Matches(string encodedVerifier, string code);
}
