namespace Cozy.Mobile.Core.Auth;

/// <summary>Stores the bearer token issued by the API.</summary>
public interface IAuthStore
{
  Task<string?> GetTokenAsync();

  Task SetTokenAsync(string token);

  Task ClearAsync();
}

/// <summary>Fallback for tests and desktop debugging (no secure storage available).</summary>
public sealed class InMemoryAuthStore : IAuthStore
{
  private string? _token;

  public Task<string?> GetTokenAsync() => Task.FromResult(_token);

  public Task SetTokenAsync(string token)
  {
    _token = token;
    return Task.CompletedTask;
  }

  public Task ClearAsync()
  {
    _token = null;
    return Task.CompletedTask;
  }
}
