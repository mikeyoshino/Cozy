namespace Cozy.User.App.Features.Authentication;

using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Profiles;
using Cozy.User.App.Features.Profile;
using Cozy.Mobile.Core.Social;
using Microsoft.Extensions.DependencyInjection;

public sealed class AuthRootCoordinator : IDisposable
{
  private static readonly object ActiveCoordinatorLock = new();
  private static WeakReference<AuthRootCoordinator>? _activeCoordinator;
  private readonly IServiceProvider _services;
  private readonly AuthSessionManager _sessionManager;
  private readonly IAuthStore _authStore;
  private readonly ProfileCompletionCoordinator _profileCompletion;
  private readonly SocialSession _social;
  private ProfileEditorPage? _completionPage;
  private long _completionGeneration;
  private readonly SemaphoreSlim _restoreGate = new(1, 1);
  private Window? _window;
  private AuthBootstrapPage? _bootstrapPage;
  private AuthPage? _authPage;
  private AppShell? _activeShell;
  private CancellationTokenSource? _restoreCts;
  private bool _isAuthenticated;
  private string? _activeToken;
  private long _routingGeneration;
  private int _startupRestoreRequested;
  private bool _disposed;

  public AuthRootCoordinator(IServiceProvider services, AuthSessionManager sessionManager, IAuthStore authStore,
    ProfileCompletionCoordinator profileCompletion)
  {
    _services = services;
    _sessionManager = sessionManager;
    _authStore = authStore;
    _profileCompletion = profileCompletion;
    _social = services.GetRequiredService<SocialSession>();
    _authStore.Changed += OnAuthStoreChanged;
  }

  public Window CreateWindow()
  {
    if (_window is not null)
    {
      throw new InvalidOperationException("Window was already created for this coordinator.");
    }

    _window = new Window();
    _window.Destroying += OnWindowDestroying;
    _window.Activated += OnWindowActivated;
    _window.Deactivated += OnWindowDeactivated;
    SetActiveCoordinator(this);
    EnsureBootstrapPageOnWindowThread();
    _window.Page = _bootstrapPage;
    return _window;
  }

  private async Task RestoreAndRouteAsync()
  {
    var generation = NextRoutingGeneration();
    if (_disposed)
    {
      return;
    }

    await _restoreGate.WaitAsync().ConfigureAwait(false);
    var restoreCts = new CancellationTokenSource();
    try
    {
      var previous = Interlocked.Exchange(ref _restoreCts, restoreCts);
      previous?.Cancel();
      previous?.Dispose();

      var result = await RestoreWithSupersededRetriesAsync(restoreCts.Token).ConfigureAwait(false);
      if (restoreCts.IsCancellationRequested || _disposed || result is null || !IsCurrentGeneration(generation))
      {
        return;
      }

      switch (result.State)
      {
        case SessionRestoreState.Authenticated:
          var restoredToken = result.AuthenticatedToken;

          if (string.IsNullOrWhiteSpace(restoredToken))
          {
            await ShowAuthAsync(generation).ConfigureAwait(false);
            break;
          }

          await RouteAuthenticatedAsync(restoredToken, generation).ConfigureAwait(false);
          break;
        case SessionRestoreState.SignedOut:
          await ShowAuthAsync(generation).ConfigureAwait(false);
          break;
        case SessionRestoreState.RetryRequired:
          await ShowRetryAsync(result.Message, generation).ConfigureAwait(false);
          break;
        case SessionRestoreState.Superseded:
          await ShowAuthAsync(generation).ConfigureAwait(false);
          break;
      }
    }
    finally
    {
      if (ReferenceEquals(_restoreCts, restoreCts))
      {
        _restoreCts = null;
      }

      restoreCts.Dispose();
      _restoreGate.Release();
    }
  }

  private async Task<SessionRestoreResult?> RestoreWithSupersededRetriesAsync(CancellationToken cancellationToken)
  {
    await RunOnWindowThreadAsync(() =>
    {
      var bootstrapPage = EnsureBootstrapPageOnWindowThread();
      SetRootPage(bootstrapPage);
      bootstrapPage.ShowChecking();
      RequestStartupRestoreIfNeeded();
    }).ConfigureAwait(false);

    SessionRestoreResult? result = null;
    for (var attempt = 0; attempt < 3; attempt++)
    {
      cancellationToken.ThrowIfCancellationRequested();
      try
      {
        var restore = _sessionManager.RestoreAsync(cancellationToken);
        Task intro = Task.CompletedTask;
        await RunOnWindowThreadAsync(() =>
        {
          intro = EnsureBootstrapPageOnWindowThread().PlaySplashAsync(restore);
        }).ConfigureAwait(false);
        await intro.ConfigureAwait(false);
        result = await restore.ConfigureAwait(false);
      }
      catch (AuthStoreException)
      {
        return new(SessionRestoreState.RetryRequired, Message: "auth.error.storage.failed");
      }
      catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
      {
        return null;
      }

      if (result.State != SessionRestoreState.Superseded)
      {
        return result;
      }
    }

    return result;
  }

  private async Task ShowAuthAsync(long generation)
  {
    if (_disposed || !IsCurrentGeneration(generation))
    {
      return;
    }

    await RunOnWindowThreadAsync(() =>
    {
      if (_disposed || !IsCurrentGeneration(generation))
      {
        return;
      }

      var next = _services.GetRequiredService<AuthPage>();
      next.AcceptedSession += OnAcceptedSession;
      _isAuthenticated = false;
      _activeToken = null;
      _social.Stop();
      DetachAuthPage();
      DetachCompletionPage();
      _authPage = next;
      SetRootPage(_authPage);
      RequestStartupRestoreIfNeeded();
    }).ConfigureAwait(false);
  }

  private async Task RouteAuthenticatedAsync(string expectedToken, long generation)
  {
    if (_disposed || !IsCurrentGeneration(generation)) return;
    var result = await _profileCompletion.CheckAsync(expectedToken, generation, IsCurrentGeneration).ConfigureAwait(false);
    if (_disposed || !IsCurrentGeneration(generation)) return;
    if (result.State == ProfileCompletionState.Complete)
    {
      _social.Activate(result.Profile!.UserId, expectedToken);
      await ShowAppShellAsync(expectedToken, generation).ConfigureAwait(false);
      return;
    }
    if (result.State == ProfileCompletionState.RetryRequired)
    {
      await ShowRetryAsync(result.Error, generation).ConfigureAwait(false);
      return;
    }
    if (result.State != ProfileCompletionState.Required) return;
    try
    {
      if (!string.Equals(await _authStore.GetTokenAsync().ConfigureAwait(false), expectedToken, StringComparison.Ordinal)) return;
      await RunOnWindowThreadAsync(() =>
      {
        if (_disposed || !IsCurrentGeneration(generation)) return;
        DetachAuthPage();
        DetachCompletionPage();
        var page = _services.GetRequiredService<ProfileEditorPage>();
        page.ConfigureCompletion(expectedToken);
        page.Saved += OnProfileSaved;
        page.Cancelled += OnProfileCancelled;
        _completionPage = page;
        _completionGeneration = generation;
        _isAuthenticated = true;
        _activeToken = expectedToken;
        SetRootPage(page);
      }).ConfigureAwait(false);
    }
    catch (AuthStoreException)
    {
      await ShowRetryAsync("auth.error.storage.failed", generation).ConfigureAwait(false);
    }
  }

  private async void OnProfileSaved(object? sender, ProfileSavedEventArgs args)
  {
    if (_disposed || !ReferenceEquals(sender, _completionPage)) return;
    var generation = _completionGeneration;
    if (!IsCurrentGeneration(generation) || !string.Equals(args.ExpectedToken, _activeToken, StringComparison.Ordinal)) return;
    if (ProfileCompletionCoordinator.RequiresCompletion(args.Profile))
    {
      await RunOnWindowThreadAsync(() =>
      {
        if (!_disposed && IsCurrentGeneration(generation) && ReferenceEquals(sender, _completionPage))
          _completionPage?.ShowRemainingRequirements(args.Profile);
      }).ConfigureAwait(false);
      return;
    }
    if (!_disposed && IsCurrentGeneration(generation)) _social.Activate(args.Profile.UserId, args.ExpectedToken);
    await ShowAppShellAsync(args.ExpectedToken, generation).ConfigureAwait(false);
  }

  private async void OnProfileCancelled(object? sender, EventArgs args)
  {
    if (_disposed || !ReferenceEquals(sender, _completionPage) || _activeToken is not { } expectedToken) return;
    var generation = _completionGeneration;
    try { await _sessionManager.LogoutAsync(expectedToken).ConfigureAwait(false); }
    catch (AuthStoreException) { await ShowRetryAsync("auth.error.storage.failed", generation).ConfigureAwait(false); }
    catch (SignOutCleanupException)
    {
      await MainThread.InvokeOnMainThreadAsync(() =>
        !_disposed && IsCurrentGeneration(generation) && _completionPage is { } page
          ? page.DisplayAlertAsync(Cozy.Mobile.Core.Social.SocialText.Get("social.notifications"),
              Cozy.Mobile.Core.Social.SocialText.Get("social.push.cleanup_retry"), Cozy.Mobile.Core.Social.SocialText.Get("social.ok"))
          : Task.CompletedTask);
    }
  }

  private async Task ShowAppShellAsync(string expectedToken, long generation)
  {
    if (_disposed || !IsCurrentGeneration(generation) || string.IsNullOrWhiteSpace(expectedToken))
    {
      return;
    }

    string? token;
    try
    {
      token = await _authStore.GetTokenAsync().ConfigureAwait(false);
    }
    catch (AuthStoreException)
    {
      await ShowRetryAsync("auth.error.storage.failed", generation).ConfigureAwait(false);
      return;
    }

    if (!string.Equals(token, expectedToken, StringComparison.Ordinal))
    {
      await ShowRetryAsync("auth.error.session.retry", generation).ConfigureAwait(false);
      return;
    }

    if (string.IsNullOrWhiteSpace(token))
    {
      await ShowAuthAsync(generation).ConfigureAwait(false);
      return;
    }

    await RunOnWindowThreadAsync(() =>
    {
      if (_disposed || !IsCurrentGeneration(generation))
      {
        return;
      }

      var shell = _activeShell is not null && string.Equals(_activeToken, expectedToken, StringComparison.Ordinal)
        ? _activeShell
        : new AppShell();
      _isAuthenticated = true;
      _activeToken = expectedToken;
      _activeShell = shell;
      DetachAuthPage();
      DetachCompletionPage();
      SetRootPage(shell);
      RequestStartupRestoreIfNeeded();
      _ = _services.GetRequiredService<Cozy.User.App.Features.Community.NativePushCoordinator>().ActivateAsync();
    }).ConfigureAwait(false);

    try
    {
      var latestToken = await _authStore.GetTokenAsync().ConfigureAwait(false);
      if (!string.Equals(latestToken, expectedToken, StringComparison.Ordinal) && IsCurrentGeneration(generation))
      {
        await ShowAuthAsync(generation).ConfigureAwait(false);
      }
    }
    catch (AuthStoreException)
    {
      await ShowRetryAsync("auth.error.storage.failed", generation).ConfigureAwait(false);
    }
  }

  private async Task ShowRetryAsync(string? message, long generation)
  {
    if (_disposed || !IsCurrentGeneration(generation))
    {
      return;
    }

    await RunOnWindowThreadAsync(() =>
    {
      if (_disposed || !IsCurrentGeneration(generation))
      {
        return;
      }

      var bootstrapPage = EnsureBootstrapPageOnWindowThread();
      var text = string.IsNullOrWhiteSpace(message)
        ? AuthText.RetryMessageDefault
        : message.StartsWith("auth.", StringComparison.Ordinal) ? AuthText.Get(message) : message;
      _isAuthenticated = false;
      _activeToken = null;
      DetachAuthPage();
      DetachCompletionPage();
      SetRootPage(bootstrapPage);
      bootstrapPage.ShowRetry(text);
      RequestStartupRestoreIfNeeded();
    }).ConfigureAwait(false);
  }

  private void SetRootPage(Page page)
  {
    if (_window!.Page is { } previous && !ReferenceEquals(previous, page))
    {
#if ANDROID
      if (previous is AppShell shell) AuthShellRetirement.RemoveFragments(shell);
#endif
      previous.Handler?.DisconnectHandler();
      if (previous is AppShell retiredShell)
      {
        retiredShell.RetireProfilePages();
        retiredShell.Items.Clear();
        if (ReferenceEquals(_activeShell, retiredShell)) _activeShell = null;
      }
      if (previous is ProfileEditorPage editor) editor.Dispose();
    }
    _window.Page = page;
  }

  private AuthBootstrapPage EnsureBootstrapPageOnWindowThread()
  {
    if (_bootstrapPage is not null)
    {
      return _bootstrapPage;
    }

    _bootstrapPage = new AuthBootstrapPage();
    _bootstrapPage.RetryRequested += OnRetryRequested;
    _bootstrapPage.Appearing += OnBootstrapAppearing;
    return _bootstrapPage;
  }

  private void OnBootstrapAppearing(object? sender, EventArgs e) => RequestStartupRestoreIfNeeded();

  private async void RequestStartupRestoreIfNeeded()
  {
    if (Interlocked.Exchange(ref _startupRestoreRequested, 1) != 0)
    {
      return;
    }

    try
    {
      await RestoreAndRouteAsync();
    }
    catch (OperationCanceledException) when (_disposed) { }
  }

  private async void OnRetryRequested(object? sender, EventArgs e)
  {
    try
    {
      await RestoreAndRouteAsync().ConfigureAwait(false);
    }
    catch (OperationCanceledException) { }
  }

  private async void OnAcceptedSession(object? sender, AcceptedSessionEventArgs args)
  {
    if (!ReferenceEquals(sender, _authPage))
    {
      return;
    }

    try
    {
      var expectedToken = args.Session.AccessToken;
      if (string.IsNullOrWhiteSpace(expectedToken))
      {
        return;
      }

      var generation = NextRoutingGeneration();
      await RouteAuthenticatedAsync(expectedToken, generation).ConfigureAwait(false);
    }
    catch (OperationCanceledException) { }
  }

  private async void OnAuthStoreChanged(object? sender, EventArgs e)
  {
    if (_disposed)
    {
      return;
    }
    if (_isAuthenticated) _services.GetRequiredService<Cozy.User.App.Features.Community.NativePushCoordinator>().ClearDeferred();

    var changeGeneration = NextRoutingGeneration();
    string? token;
    try
    {
      token = await _authStore.GetTokenAsync().ConfigureAwait(false);
    }
    catch (AuthStoreException)
    {
      await ShowRetryAsync("auth.error.storage.failed", changeGeneration).ConfigureAwait(false);
      return;
    }

    if (_disposed || !IsCurrentGeneration(changeGeneration)) return;
    if (string.IsNullOrWhiteSpace(token))
    {
      if (_isAuthenticated || _window?.Page is AppShell || _completionPage is not null || _authPage is null)
      {
        await ShowAuthAsync(changeGeneration).ConfigureAwait(false);
      }

      return;
    }

    if (string.Equals(token, _activeToken, StringComparison.Ordinal))
    {
      return;
    }

    await RestoreAndRouteAsync().ConfigureAwait(false);
  }

  private void OnWindowDestroying(object? sender, EventArgs e) => Dispose();
  private void OnWindowActivated(object? sender, EventArgs e) => _social.SetForeground(true);
  private void OnWindowDeactivated(object? sender, EventArgs e) => _social.SetForeground(false);

  private async Task RunOnWindowThreadAsync(Action action)
  {
    if (_window?.Dispatcher is not { } dispatcher)
    {
      return;
    }

    if (!dispatcher.IsDispatchRequired)
    {
      action();
      return;
    }

    var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    dispatcher.Dispatch(() =>
    {
      try
      {
        action();
        completion.TrySetResult();
      }
      catch (Exception error)
      {
        completion.TrySetException(error);
      }
    });
    await completion.Task.ConfigureAwait(false);
  }

  private long NextRoutingGeneration()
  {
    _profileCompletion.CancelPendingWork();
    return Interlocked.Increment(ref _routingGeneration);
  }

  private bool IsCurrentGeneration(long generation) => generation == Volatile.Read(ref _routingGeneration);

  internal static Task RequestAuthGateAsync()
  {
    lock (ActiveCoordinatorLock)
    {
      if (_activeCoordinator is not null && _activeCoordinator.TryGetTarget(out var coordinator))
      {
        return coordinator.ShowAuthAsync(coordinator.NextRoutingGeneration());
      }
    }

    return Task.CompletedTask;
  }

  private static void SetActiveCoordinator(AuthRootCoordinator coordinator)
  {
    lock (ActiveCoordinatorLock)
    {
      _activeCoordinator = new WeakReference<AuthRootCoordinator>(coordinator);
    }
  }

  private static void ClearActiveCoordinator(AuthRootCoordinator coordinator)
  {
    lock (ActiveCoordinatorLock)
    {
      if (_activeCoordinator is not null && _activeCoordinator.TryGetTarget(out var active) && ReferenceEquals(active, coordinator))
      {
        _activeCoordinator = null;
      }
    }
  }

  private void DetachAuthPage()
  {
    if (_authPage is null)
    {
      return;
    }

    _authPage.AcceptedSession -= OnAcceptedSession;
    _authPage.Dispose();
    _authPage = null;
  }

  private void DetachCompletionPage()
  {
    if (_completionPage is null) return;
    _completionPage.Saved -= OnProfileSaved;
    _completionPage.Cancelled -= OnProfileCancelled;
    _completionPage.Dispose();
    _completionPage = null;
  }

  public void Dispose()
  {
    if (_disposed)
    {
      return;
    }

    _disposed = true;
    _authStore.Changed -= OnAuthStoreChanged;
    if (_window is not null)
    {
      _window.Destroying -= OnWindowDestroying;
      _window.Activated -= OnWindowActivated;
      _window.Deactivated -= OnWindowDeactivated;
    }

    if (_bootstrapPage is not null)
    {
      _bootstrapPage.RetryRequested -= OnRetryRequested;
      _bootstrapPage.Appearing -= OnBootstrapAppearing;
      _bootstrapPage = null;
    }

    ClearActiveCoordinator(this);
    DetachAuthPage();
    DetachCompletionPage();
    _activeShell?.RetireProfilePages();
    _profileCompletion.Dispose();
    _social.Stop();
    var restore = Interlocked.Exchange(ref _restoreCts, null);
    restore?.Cancel();
    restore?.Dispose();
  }
}
