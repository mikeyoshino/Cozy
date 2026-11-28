namespace Cozy.Mobile.Core.Auth;

using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Mobile.Core.Api;

public enum SessionRestoreState
{
  SignedOut,
  Authenticated,
  RetryRequired,
  Superseded
}

public sealed record SessionRestoreResult(
  SessionRestoreState State,
  GetMeResponse? User = null,
  string? Message = null)
{
  public string? AuthenticatedToken { get; init; }
}

public sealed class AcceptedSessionEventArgs(AuthSessionResponse session) : EventArgs
{
  public AuthSessionResponse Session { get; } = session;
}

/// <summary>Coordinates session restore and accepted-session writes.</summary>
public sealed class AuthSessionManager : IDisposable
{
  private readonly ICozyApi _api;
  private readonly IAuthStore _store;
  private readonly ISignOutParticipant? _signOut;
  private long _storeVersion;

  public AuthSessionManager(ICozyApi api, IAuthStore store, ISignOutParticipant? signOut = null)
  {
    _api = api;
    _store = store;
    _signOut = signOut;
    _store.Changed += OnStoreChanged;
  }

  public event EventHandler<AcceptedSessionEventArgs>? AcceptedSession;

  public async Task<SessionRestoreResult> RestoreAsync(CancellationToken cancellationToken = default)
  {
    cancellationToken.ThrowIfCancellationRequested();
    var initialVersion = Volatile.Read(ref _storeVersion);
    var initialToken = await _store.GetTokenAsync().ConfigureAwait(false);
    if (string.IsNullOrWhiteSpace(initialToken))
    {
      return new(SessionRestoreState.SignedOut);
    }

    ApiResult<GetMeResponse> response;
    try
    {
      response = await _api.GetMeAsync(cancellationToken).ConfigureAwait(false);
    }
    catch (HttpRequestException)
    {
      return await BuildRetryOrReplacementResultAsync(initialVersion, initialToken, "auth.error.network.unavailable")
        .ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
      return await BuildRetryOrReplacementResultAsync(initialVersion, initialToken, "auth.error.network.timeout")
        .ConfigureAwait(false);
    }

    var replacementResult = await TryBuildReplacementResultAsync(initialVersion, initialToken).ConfigureAwait(false);
    if (replacementResult is not null)
    {
      return replacementResult;
    }

    if (response.Success && response.Data is { } user)
    {
      return new(SessionRestoreState.Authenticated, user) { AuthenticatedToken = initialToken };
    }

    if (IsInvalidIdentity(response))
    {
      if (await _store.ClearIfCurrentAsync(initialToken).ConfigureAwait(false))
      {
        return new(SessionRestoreState.SignedOut);
      }

      var latestToken = await _store.GetTokenAsync().ConfigureAwait(false);
      return string.IsNullOrWhiteSpace(latestToken)
        ? new(SessionRestoreState.SignedOut)
        : new(SessionRestoreState.Superseded);
    }

    if (response.HttpStatus is 500 or 502 or 503 or 504)
    {
      return new(SessionRestoreState.RetryRequired,
        Message: NormalizeTranslationMessage(response.Message, "auth.error.network.unavailable"));
    }

    if (response.HttpStatus == 404 && response.Code != (int)IdentityErrorCode.UserNotFound)
    {
      return new(SessionRestoreState.RetryRequired,
        Message: NormalizeTranslationMessage(response.Message, "auth.error.session.retry"));
    }

    return new(SessionRestoreState.RetryRequired,
      Message: NormalizeTranslationMessage(response.Message, "auth.error.session.retry"));
  }

  public async Task<bool> AcceptAsync(AuthSessionResponse session, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(session);
    if (string.IsNullOrWhiteSpace(session.AccessToken))
    {
      throw new AuthStoreException("Access token is missing.");
    }

    cancellationToken.ThrowIfCancellationRequested();
    try
    {
      await _store.SetTokenAsync(session.AccessToken).ConfigureAwait(false);
    }
    catch (AuthStoreException)
    {
      throw;
    }
    catch (InvalidOperationException exception)
    {
      throw new AuthStoreException("Secure storage is unavailable.", exception);
    }
    catch (UnauthorizedAccessException exception)
    {
      throw new AuthStoreException("Secure storage access was denied.", exception);
    }
    catch (IOException exception)
    {
      throw new AuthStoreException("Secure storage write failed.", exception);
    }

    if (cancellationToken.IsCancellationRequested)
    {
      await _store.ClearIfCurrentAsync(session.AccessToken).ConfigureAwait(false);
      return false;
    }

    var latestToken = await _store.GetTokenAsync().ConfigureAwait(false);
    if (!string.Equals(latestToken, session.AccessToken, StringComparison.Ordinal))
    {
      return false;
    }

    if (cancellationToken.IsCancellationRequested)
    {
      await _store.ClearIfCurrentAsync(session.AccessToken).ConfigureAwait(false);
      return false;
    }

    AcceptedSession?.Invoke(this, new AcceptedSessionEventArgs(session));
    return true;
  }

  public async Task LogoutAsync()
  {
    var expectedToken = await _store.GetTokenAsync();
    if (!string.IsNullOrWhiteSpace(expectedToken)) await LogoutAsync(expectedToken);
  }
  public async Task<bool> LogoutAsync(string expectedToken)
  {
    if (await _store.GetTokenAsync() != expectedToken) return false;
    if (_signOut is not null) await _signOut.BeforeSignOutAsync(expectedToken);
    return await _store.ClearIfCurrentAsync(expectedToken);
  }

  private static bool IsInvalidIdentity(ApiResult<GetMeResponse> response) =>
    response.HttpStatus == 401 ||
    response.Code == (int)IdentityErrorCode.UserNotFound;

  private async Task<SessionRestoreResult?> TryBuildReplacementResultAsync(long initialVersion, string initialToken)
  {
    var latestToken = await _store.GetTokenAsync().ConfigureAwait(false);
    var latestVersion = Volatile.Read(ref _storeVersion);
    var replaced = latestVersion != initialVersion || !string.Equals(initialToken, latestToken, StringComparison.Ordinal);
    if (!replaced)
    {
      return null;
    }

    return string.IsNullOrWhiteSpace(latestToken)
      ? new(SessionRestoreState.SignedOut)
      : new(SessionRestoreState.Superseded);
  }

  private async Task<SessionRestoreResult> BuildRetryOrReplacementResultAsync(
    long initialVersion,
    string initialToken,
    string fallbackRetryMessage)
  {
    var replacementResult = await TryBuildReplacementResultAsync(initialVersion, initialToken).ConfigureAwait(false);
    return replacementResult ?? new(SessionRestoreState.RetryRequired, Message: fallbackRetryMessage);
  }

  private static string NormalizeTranslationMessage(string? message, string fallbackKey) =>
    !string.IsNullOrWhiteSpace(message) && message.StartsWith("auth.", StringComparison.Ordinal)
      ? message
      : fallbackKey;

  private void OnStoreChanged(object? sender, EventArgs eventArgs) => Interlocked.Increment(ref _storeVersion);

  public void Dispose() => _store.Changed -= OnStoreChanged;
}
