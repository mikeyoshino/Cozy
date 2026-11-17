namespace Cozy.Platform.Identity;

using Cozy.Features.Identity;

public interface ITokenService
{
  string CreateAccessToken(User user);

  string CreateRefreshToken();
}
