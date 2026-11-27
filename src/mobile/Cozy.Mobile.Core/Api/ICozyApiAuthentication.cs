namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Identity.Authentication;

public partial interface ICozyApi
{
  Task<ApiResult<AuthSessionResponse>> LoginEmailAsync(LoginEmailCommand command, CancellationToken cancellationToken = default);
  Task<ApiResult<AuthSessionResponse>> RegisterEmailAsync(RegisterEmailCommand command, CancellationToken cancellationToken = default);
  Task<ApiResult<RequestOtpResponse>> RequestOtpAsync(RequestOtpCommand command, CancellationToken cancellationToken = default);
}
