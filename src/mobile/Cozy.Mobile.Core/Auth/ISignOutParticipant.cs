namespace Cozy.Mobile.Core.Auth;

public interface ISignOutParticipant
{
  Task BeforeSignOutAsync();
  Task BeforeSignOutAsync(string expectedToken) => BeforeSignOutAsync();
}
