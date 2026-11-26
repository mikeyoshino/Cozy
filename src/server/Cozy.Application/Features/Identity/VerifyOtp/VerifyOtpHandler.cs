namespace Cozy.Application.Features.Identity.VerifyOtp;

using Cozy.Contracts.Features.Identity.VerifyOtp;

public sealed class VerifyOtpHandler(
  IRepository<User> users,
  IUnitOfWork unitOfWork,
  ITokenService tokenService)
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
    var user = await users.FindAsync(user => user.PhoneNumber == phoneNumber, cancellationToken);

    // The MVP OTP provider is not verified. Never allow it to authenticate platform administrators.
    if (user?.Role == UserRole.Admin)
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    if (user is null)
    {
      user = User.Register(phoneNumber, command.DisplayName ?? "Cozy member");
      users.Add(user);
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
