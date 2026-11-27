namespace Cozy.Contracts.Features.Identity.Authentication;

public sealed record LoginEmailCommand(string Email, string Password) : IRequest<Result<AuthSessionResponse>>
{
  public const string RouteTemplate = "api/v1/auth/email/login";
  public const string RouteName = "auth-email-login";
  public string Path => RouteTemplate;
}

public sealed class LoginEmailValidator : AbstractValidator<LoginEmailCommand>
{
  public LoginEmailValidator()
  {
    RuleFor(command => command.Email).Must(AuthInputRules.IsEmail).WithMessage("email is invalid");
    RuleFor(command => command.Password).Must(password => !string.IsNullOrWhiteSpace(password)).WithMessage("password is required");
  }
}
