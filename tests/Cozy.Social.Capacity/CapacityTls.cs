namespace Cozy.Social.Capacity;

using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

public static class CapacityTls
{
  public static string LastFailure { get; private set; } = "";
  public static void Configure(SslClientAuthenticationOptions options)
  {
    if (Environment.GetEnvironmentVariable("COZY_SOCIAL_CAPACITY_TLS_SHA256") is { Length: > 0 } pin)
      options.RemoteCertificateValidationCallback = (_, certificate, _, errors) => Validate(certificate, errors, pin);
  }

  public static bool Validate(X509Certificate? certificate, SslPolicyErrors errors, string pin)
  {
    if (certificate is null || errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch) ||
        errors.HasFlag(SslPolicyErrors.RemoteCertificateNotAvailable))
    {
      LastFailure = $"certificate-present={certificate is not null}; errors={errors}";
      return false;
    }
    var hash = Convert.ToHexStringLower(SHA256.HashData(certificate.GetRawCertData()));
    var matches = hash.Equals(pin, StringComparison.OrdinalIgnoreCase);
    if (!matches) LastFailure = $"certificate-present=true; errors={errors}; expected-pin-matches=false";
    return matches;
  }
}
