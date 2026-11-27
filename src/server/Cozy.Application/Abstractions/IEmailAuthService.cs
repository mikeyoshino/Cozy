namespace Cozy.Application.Abstractions;

using Cozy.Contracts.Features.Identity.Authentication;

public interface IEmailAuthService
{
  Task<Result<AuthSessionResponse>> RegisterAsync(RegisterEmailCommand command, CancellationToken cancellationToken);
  Task<Result<AuthSessionResponse>> LoginAsync(LoginEmailCommand command, CancellationToken cancellationToken);
}
