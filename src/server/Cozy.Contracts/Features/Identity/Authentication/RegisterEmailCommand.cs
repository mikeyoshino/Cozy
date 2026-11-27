namespace Cozy.Contracts.Features.Identity.Authentication;

public sealed record RegisterEmailCommand(string Email, string Password) : IRequest<Result<AuthSessionResponse>>
{
  public const string RouteTemplate = "api/v1/auth/email/register";
  public const string RouteName = "auth-email-register";
  public string Path => RouteTemplate;
}

public sealed class RegisterEmailValidator : AbstractValidator<RegisterEmailCommand>
{
  public RegisterEmailValidator()
  {
    RuleFor(command => command.Email).Must(AuthInputRules.IsEmail).WithMessage("email is invalid");
    RuleFor(command => command.Password).Must(AuthInputRules.IsNewPassword).WithMessage("password must contain 12 to 128 Unicode code points");
  }
}
