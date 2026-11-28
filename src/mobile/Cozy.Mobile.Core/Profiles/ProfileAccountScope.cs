namespace Cozy.Mobile.Core.Profiles;

using Cozy.Mobile.Core.Auth;

/// <summary>Invalidates profile work immediately when secure-storage identity changes.</summary>
public sealed class ProfileAccountScope : IDisposable
{
  private readonly IAuthStore _store;
  private readonly SynchronizationContext? _context = SynchronizationContext.Current;
  private readonly object _gate = new();
  private CancellationTokenSource? _pending;
  private long _generation;
  private long _identityVersion;
  private bool _disposed;

  public ProfileAccountScope(IAuthStore store)
  {
    _store = store;
    _store.Changed += OnChanged;
  }

  public event EventHandler? Invalidated;
  public long IdentityVersion { get { lock (_gate) return _identityVersion; } }

  public ProfileAccountRequest Begin(CancellationToken cancellationToken = default)
  {
    lock (_gate)
    {
      if (_disposed) return new(_generation, new CancellationToken(true));
      CancelOnLock();
      _pending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      return new(_generation, _pending.Token);
    }
  }

  public async Task<bool> CaptureTokenAsync(ProfileAccountRequest request, string? expectedToken = null)
  {
    if (!IsCurrent(request)) return false;
    var token = await _store.GetTokenAsync();
    if (!IsCurrent(request) || string.IsNullOrWhiteSpace(token) ||
        (expectedToken is not null && !string.Equals(token, expectedToken, StringComparison.Ordinal)))
      return false;
    request.Token = token;
    return true;
  }

  public bool IsCurrent(ProfileAccountRequest request)
  {
    lock (_gate)
      return !_disposed && request.Generation == _generation && !request.CancellationToken.IsCancellationRequested;
  }

  public async Task<bool> IsCurrentAsync(ProfileAccountRequest request)
  {
    if (!IsCurrent(request)) return false;
    var token = await _store.GetTokenAsync();
    return IsCurrent(request) && string.Equals(token, request.Token, StringComparison.Ordinal);
  }

  public void Cancel()
  {
    lock (_gate) CancelOnLock();
  }

  private void CancelOnLock()
  {
    _generation++;
    _pending?.Cancel();
    _pending?.Dispose();
    _pending = null;
  }

  private void OnChanged(object? sender, EventArgs args)
  {
    long identityVersion;
    lock (_gate)
    {
      CancelOnLock();
      identityVersion = ++_identityVersion;
    }
    void Notify()
    {
      lock (_gate)
      {
        if (_disposed || identityVersion != _identityVersion) return;
        Invalidated?.Invoke(this, EventArgs.Empty);
      }
    }
    if (_context is not null && SynchronizationContext.Current != _context)
      _context.Post(_ => Notify(), null);
    else
      Notify();
  }

  public void Dispose()
  {
    lock (_gate)
    {
      if (_disposed) return;
      _disposed = true;
      CancelOnLock();
    }
    _store.Changed -= OnChanged;
    Invalidated = null;
  }
}

public sealed class ProfileAccountRequest(long generation, CancellationToken cancellationToken)
{
  internal long Generation { get; } = generation;
  public CancellationToken CancellationToken { get; } = cancellationToken;
  public string? Token { get; internal set; }
}
