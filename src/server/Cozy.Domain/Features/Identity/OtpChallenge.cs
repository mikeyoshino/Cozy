namespace Cozy.Domain.Features.Identity;

using Cozy.Domain.Common;

public enum OtpCheck { Unavailable, Expired, Locked, Incorrect, Accepted }

public sealed class OtpChallenge
{
  private OtpChallenge() { }

  public Guid Id { get; private set; }
  public string PhoneNumber { get; private set; } = "";
  public string Purpose { get; private set; } = "";
  public string CodeVerifier { get; private set; } = "";
  public DateTimeOffset CreatedAt { get; private set; }
  public DateTimeOffset ExpiresAt { get; private set; }
  public int FailedAttempts { get; private set; }
  public bool IsDelivered { get; private set; }
  public DateTimeOffset? InvalidatedAt { get; private set; }
  public DateTimeOffset? ConsumedAt { get; private set; }

  public static OtpChallenge Create(string phoneNumber, string purpose, string codeVerifier, DateTimeOffset now)
  {
    if (purpose is not ("login" or "signup")) throw new DomainException("otp_purpose_invalid", "OTP purpose is invalid");
    return new()
    {
      Id = Guid.NewGuid(), PhoneNumber = Guard.NotEmpty(phoneNumber, nameof(phoneNumber)),
      Purpose = purpose, CodeVerifier = Guard.NotEmpty(codeVerifier, nameof(codeVerifier)),
      CreatedAt = now, ExpiresAt = now.AddMinutes(5)
    };
  }

  public void MarkDelivered() => IsDelivered = true;
  public void Invalidate(DateTimeOffset now) => InvalidatedAt ??= now;

  public OtpCheck Check(bool codeMatches, DateTimeOffset now)
  {
    if (!IsDelivered || InvalidatedAt is not null || ConsumedAt is not null) return OtpCheck.Unavailable;
    if (now >= ExpiresAt) return OtpCheck.Expired;
    if (FailedAttempts >= 5) return OtpCheck.Locked;
    if (!codeMatches)
    {
      FailedAttempts++;
      return FailedAttempts >= 5 ? OtpCheck.Locked : OtpCheck.Incorrect;
    }

    ConsumedAt = now;
    return OtpCheck.Accepted;
  }
}
