namespace Cozy.Contracts.Features.Identity.Authentication;

public sealed record RequestOtpCommand(string PhoneNumber, string Purpose) : IRequest<Result<RequestOtpResponse>>
{
  public const string RouteTemplate = "api/v1/auth/otp/request";
  public const string RouteName = "auth-request-otp";
  public string Path => RouteTemplate;
}

public sealed record RequestOtpResponse(Guid ChallengeId, DateTimeOffset ServerNow, DateTimeOffset ExpiresAt,
  DateTimeOffset ResendAllowedAt, string? DevelopmentCode);

public sealed class RequestOtpValidator : AbstractValidator<RequestOtpCommand>
{
  public RequestOtpValidator()
  {
    RuleFor(command => command.Purpose).Must(purpose => purpose is "login" or "signup").WithMessage("purpose must be login or signup");
    RuleFor(command => command.PhoneNumber).Must((command, phone) =>
      AuthInputRules.TryNormalizePhone(phone, command.Purpose == "signup", out _)).WithMessage("phone number is invalid");
  }
}
