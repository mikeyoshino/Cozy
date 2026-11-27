namespace Cozy.Application.Features.Identity.Authentication;

using Cozy.Contracts.Features.Identity.Authentication;

public sealed class RequestOtpHandler(IOtpAuthService authentication)
  : IRequestHandler<RequestOtpCommand, Result<RequestOtpResponse>>
{
  public Task<Result<RequestOtpResponse>> Handle(RequestOtpCommand command, CancellationToken cancellationToken) =>
    authentication.RequestAsync(command, cancellationToken);
}
