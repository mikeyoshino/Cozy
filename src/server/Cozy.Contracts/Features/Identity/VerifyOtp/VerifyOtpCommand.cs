namespace Cozy.Contracts.Features.Identity.VerifyOtp;

using Cozy.Contracts.Features.Identity.Authentication;

public sealed record VerifyOtpCommand(Guid ChallengeId, string OtpCode)
  : IRequest<Result<VerifyOtpResponse>>
{
  public const string RouteTemplate = "api/v1/auth/otp/verify";
  public const string RouteName = "auth-verify-otp";

  public string Path => RouteTemplate;
}

public sealed record VerifyOtpResponse(string AccessToken, string RefreshToken, AuthUser User)
  : AuthSessionResponse(AccessToken, RefreshToken, User);

public sealed record AuthUser(Guid Id, string? PhoneNumber, string DisplayName, string Role, bool IsVerified, string? Email = null);

public sealed class VerifyOtpValidator : AbstractValidator<VerifyOtpCommand>
{
  public VerifyOtpValidator()
  {
    RuleFor(request => request.ChallengeId).NotEmpty();
    RuleFor(request => request.OtpCode).NotEmpty().Matches(@"\A[0-9]{6}\z");
  }
}
