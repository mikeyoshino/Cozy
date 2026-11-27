namespace Cozy.Mobile.Shared.Auth;

using Cozy.Mobile.Core.Auth;

/// <summary>Stores the bearer token in the platform secure storage.</summary>
public sealed class SecureAuthStore : IAuthStore
{
  private const string TokenKey = "cozy.access-token";
  private readonly SemaphoreSlim _gate = new(1, 1);

  public event EventHandler? Changed;

  public async Task<string?> GetTokenAsync()
  {
    await _gate.WaitAsync().ConfigureAwait(false);
    try
    {
      return await ReadTokenCoreAsync().ConfigureAwait(false);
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
      var current = await ReadTokenCoreAsync().ConfigureAwait(false);
      if (!string.Equals(current, token, StringComparison.Ordinal))
      {
        await WriteTokenCoreAsync(token).ConfigureAwait(false);
        changed = true;
      }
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
      var current = await ReadTokenCoreAsync().ConfigureAwait(false);
      if (!string.IsNullOrWhiteSpace(current))
      {
        RemoveTokenCore();
        changed = true;
      }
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
      var current = await ReadTokenCoreAsync().ConfigureAwait(false);
      if (string.Equals(current, expectedToken, StringComparison.Ordinal))
      {
        RemoveTokenCore();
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

  private static async Task<string?> ReadTokenCoreAsync()
  {
    try
    {
      return await SecureStorage.Default.GetAsync(TokenKey).ConfigureAwait(false);
    }
    catch (InvalidOperationException exception)
    {
      throw new AuthStoreException("Secure storage is unavailable.", exception);
    }
    catch (UnauthorizedAccessException exception)
    {
      throw new AuthStoreException("Secure storage access was denied.", exception);
    }
  }

  private static async Task WriteTokenCoreAsync(string token)
  {
    try
    {
      await SecureStorage.Default.SetAsync(TokenKey, token).ConfigureAwait(false);
    }
    catch (InvalidOperationException exception)
    {
      throw new AuthStoreException("Secure storage is unavailable.", exception);
    }
    catch (UnauthorizedAccessException exception)
    {
      throw new AuthStoreException("Secure storage access was denied.", exception);
    }
  }

  private static void RemoveTokenCore()
  {
    try
    {
      SecureStorage.Default.Remove(TokenKey);
    }
    catch (InvalidOperationException exception)
    {
      throw new AuthStoreException("Secure storage is unavailable.", exception);
    }
    catch (UnauthorizedAccessException exception)
    {
      throw new AuthStoreException("Secure storage access was denied.", exception);
    }
  }
}
