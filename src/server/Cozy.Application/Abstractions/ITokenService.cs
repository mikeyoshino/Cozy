namespace Cozy.Application.Abstractions;

using Cozy.Application.Abstractions;

public interface ITokenService
{
  string CreateAccessToken(User user);

  string CreateRefreshToken();
}
