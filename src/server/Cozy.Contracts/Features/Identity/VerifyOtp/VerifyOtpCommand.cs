namespace Cozy.Contracts.Features.Identity.VerifyOtp;

public sealed record VerifyOtpCommand(string PhoneNumber, string OtpCode, string? DisplayName)
  : IRequest<Result<VerifyOtpResponse>>
{
  public const string RouteTemplate = "api/v1/auth/otp/verify";
  public const string RouteName = "auth-verify-otp";

  public string Path => RouteTemplate;
}

public sealed record VerifyOtpResponse(string AccessToken, string RefreshToken, AuthUser User);

public sealed record AuthUser(Guid Id, string PhoneNumber, string DisplayName, string Role, bool IsVerified);

public sealed class VerifyOtpValidator : AbstractValidator<VerifyOtpCommand>
{
  public VerifyOtpValidator()
  {
    RuleFor(request => request.PhoneNumber)
      .NotEmpty()
      .Matches(@"^\+?[0-9]{9,15}$")
      .WithMessage("phone number is invalid");

    RuleFor(request => request.OtpCode).NotEmpty().Length(6);
  }
}
