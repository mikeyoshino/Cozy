namespace Cozy.Application.Features.Identity.VerifyOtp;

using Cozy.Contracts.Features.Identity.VerifyOtp;

public sealed class VerifyOtpHandler(IOtpAuthService authentication)
  : IRequestHandler<VerifyOtpCommand, Result<VerifyOtpResponse>>
{
  public Task<Result<VerifyOtpResponse>> Handle(
    VerifyOtpCommand command,
    CancellationToken cancellationToken)
    => authentication.VerifyAsync(command, cancellationToken);
}
