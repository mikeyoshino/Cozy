namespace Cozy.Mobile.Core.Auth;

using Cozy.Contracts.Features.Identity.Authentication;

public enum AuthStageIdentifier
{
  Identifier,
  EmailPassword,
  SignupEmail,
  SignupPhone,
  Otp
}

public sealed record AuthChallenge(
  Guid ChallengeId,
  string PhoneNumber,
  string Purpose,
  DateTimeOffset ServerNow,
  DateTimeOffset ExpiresAt,
  DateTimeOffset ResendAllowedAt,
  string? DevelopmentCode)
{
  public static AuthChallenge FromResponse(RequestOtpResponse response, string phoneNumber, string purpose) =>
    new(response.ChallengeId, phoneNumber, purpose, response.ServerNow, response.ExpiresAt,
      response.ResendAllowedAt, response.DevelopmentCode);
}
