namespace Cozy.Application.Abstractions;

using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;

public interface IOtpAuthService
{
  Task<Result<RequestOtpResponse>> RequestAsync(RequestOtpCommand command, CancellationToken cancellationToken);
  Task<Result<VerifyOtpResponse>> VerifyAsync(VerifyOtpCommand command, CancellationToken cancellationToken);
}
