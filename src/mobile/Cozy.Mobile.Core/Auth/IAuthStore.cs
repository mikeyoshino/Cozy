namespace Cozy.Mobile.Core.Auth;

/// <summary>Storage abstraction for the active bearer token.</summary>
public interface IAuthStore
{
  event EventHandler? Changed;

  Task<string?> GetTokenAsync();

  Task SetTokenAsync(string token);

  Task ClearAsync();

  Task<bool> ClearIfCurrentAsync(string expectedToken);
}

public sealed class AuthStoreException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>Fallback for tests and desktop debugging (no secure storage available).</summary>
public sealed class InMemoryAuthStore : IAuthStore
{
  private readonly SemaphoreSlim _gate = new(1, 1);
  private string? _token;

  public event EventHandler? Changed;

  public async Task<string?> GetTokenAsync()
  {
    await _gate.WaitAsync().ConfigureAwait(false);
    try
    {
      return _token;
    }
    finally
    {
      _gate.Release();
    }
  }

  public async Task SetTokenAsync(string token)
  {
    if (string.IsNullOrWhiteSpace(token))
    {
      throw new AuthStoreException("Access token is required.");
    }

    var changed = false;
    await _gate.WaitAsync().ConfigureAwait(false);
    try
    {
      changed = !string.Equals(_token, token, StringComparison.Ordinal);
      _token = token;
    }
    finally
    {
      _gate.Release();
    }

    if (changed)
    {
      Changed?.Invoke(this, EventArgs.Empty);
    }
  }

  public async Task ClearAsync()
  {
    var changed = false;
    await _gate.WaitAsync().ConfigureAwait(false);
    try
    {
      changed = _token is not null;
      _token = null;
    }
    finally
    {
      _gate.Release();
    }

    if (changed)
    {
      Changed?.Invoke(this, EventArgs.Empty);
    }
  }

  public async Task<bool> ClearIfCurrentAsync(string expectedToken)
  {
    if (string.IsNullOrWhiteSpace(expectedToken))
    {
      return false;
    }

    var cleared = false;
    await _gate.WaitAsync().ConfigureAwait(false);
    try
    {
      if (string.Equals(_token, expectedToken, StringComparison.Ordinal))
      {
        _token = null;
        cleared = true;
      }
    }
    finally
    {
      _gate.Release();
    }

    if (cleared)
    {
      Changed?.Invoke(this, EventArgs.Empty);
    }

    return cleared;
  }
}
