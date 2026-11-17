namespace Cozy.Application.Identity.VerifyOtp;

using Cozy.Application.Abstractions;

public sealed class VerifyOtpHandler(
  IUserRepository userRepository,
  ITokenService tokenService,
  IUnitOfWork unitOfWork)
  : IRequestHandler<VerifyOtpCommand, Result<VerifyOtpResponse>>
{
  /// <remarks>
  /// MVP: the SMS provider is not wired yet, so the code is not checked here. The production
  /// implementation validates a hashed, single-use code with a 5-minute TTL (ADR-0004).
  /// </remarks>
  public async Task<Result<VerifyOtpResponse>> Handle(
    VerifyOtpCommand command,
    CancellationToken cancellationToken)
  {
    var phoneNumber = command.PhoneNumber.Trim();
    var user = await userRepository.FindByPhoneAsync(phoneNumber, cancellationToken);

    if (user is null)
    {
      user = User.Register(phoneNumber, command.DisplayName ?? "Cozy member");
      userRepository.Add(user);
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
