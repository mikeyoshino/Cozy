namespace Cozy.Mobile.Shared.Auth;

using Cozy.Mobile.Core.Auth;

/// <summary>Stores the bearer token in the platform secure storage.</summary>
public sealed class SecureAuthStore : IAuthStore
{
  private const string TokenKey = "cozy.access-token";

  public Task<string?> GetTokenAsync() => SecureStorage.Default.GetAsync(TokenKey);

  public Task SetTokenAsync(string token) => SecureStorage.Default.SetAsync(TokenKey, token);

  public Task ClearAsync()
  {
    SecureStorage.Default.Remove(TokenKey);
    return Task.CompletedTask;
  }
}
