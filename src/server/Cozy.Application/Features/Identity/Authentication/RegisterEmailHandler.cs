namespace Cozy.Application.Features.Identity.Authentication;

using Cozy.Contracts.Features.Identity.Authentication;

public sealed class RegisterEmailHandler(IEmailAuthService authentication)
  : IRequestHandler<RegisterEmailCommand, Result<AuthSessionResponse>>
{
  public Task<Result<AuthSessionResponse>> Handle(RegisterEmailCommand command, CancellationToken cancellationToken) =>
    authentication.RegisterAsync(command, cancellationToken);
}
