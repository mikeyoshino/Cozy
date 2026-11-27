namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Identity.Authentication;

public sealed partial class CozyApi
{
  public Task<ApiResult<AuthSessionResponse>> LoginEmailAsync(LoginEmailCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<AuthSessionResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<AuthSessionResponse>> RegisterEmailAsync(RegisterEmailCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<AuthSessionResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<RequestOtpResponse>> RequestOtpAsync(RequestOtpCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<RequestOtpResponse>(command.Path, command, cancellationToken);
}
