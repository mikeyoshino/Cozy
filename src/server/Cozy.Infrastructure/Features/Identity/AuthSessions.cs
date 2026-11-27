namespace Cozy.Infrastructure.Features.Identity;

using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;

internal static class AuthSessions
{
  internal static AuthSessionResponse Create(User user, ITokenService tokens) =>
    new(tokens.CreateAccessToken(user), tokens.CreateRefreshToken(),
      new AuthUser(user.Id.Value, user.PhoneNumber, user.DisplayName, user.Role.ToString(), user.IsVerified, user.Email));
}
