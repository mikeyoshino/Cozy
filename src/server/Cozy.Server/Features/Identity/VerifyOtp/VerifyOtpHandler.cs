namespace Cozy.Features.Identity.VerifyOtp;

using Cozy.Platform.Identity;

public sealed class VerifyOtpHandler(
  IUserStore userStore,
  ITokenService tokenService,
  IUnitOfWork unitOfWork)
  : IRequestHandler<VerifyOtpRequest, Result<VerifyOtpResponse>>
{
  /// <remarks>
  /// MVP: the SMS provider is not wired yet, so the code is not checked here. The production
  /// implementation validates a hashed, single-use code with a 5-minute TTL (ADR-0004).
  /// </remarks>
  public async Task<Result<VerifyOtpResponse>> Handle(
    VerifyOtpRequest command,
    CancellationToken cancellationToken)
  {
    var phoneNumber = command.PhoneNumber.Trim();
    var user = await userStore.FindByPhoneAsync(phoneNumber, cancellationToken);

    if (user is null)
    {
      user = User.Register(phoneNumber, command.DisplayName ?? "Cozy member");
      userStore.Add(user);
    }

    user.Verify();
    await unitOfWork.SaveChangesAsync(cancellationToken);

    var userDto = new AuthUser(
      user.Id.Value,
      user.PhoneNumber,
      user.DisplayName,
      user.Role.ToString(),
      user.IsVerified);

    return new VerifyOtpResponse(
      tokenService.CreateAccessToken(user),
      tokenService.CreateRefreshToken(),
      userDto);
  }
}
