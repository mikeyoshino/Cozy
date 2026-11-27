namespace Cozy.Application.Features.Identity.Authentication;

using Cozy.Contracts.Features.Identity.Authentication;

public sealed class LoginEmailHandler(IEmailAuthService authentication)
  : IRequestHandler<LoginEmailCommand, Result<AuthSessionResponse>>
{
  public Task<Result<AuthSessionResponse>> Handle(LoginEmailCommand command, CancellationToken cancellationToken) =>
    authentication.LoginAsync(command, cancellationToken);
}
