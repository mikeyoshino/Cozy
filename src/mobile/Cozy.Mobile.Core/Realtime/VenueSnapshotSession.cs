namespace Cozy.Mobile.Core.Realtime;

using System.Threading.Channels;

/// <summary>Serializes HTTP snapshots for one visible page. Pushes received during a read trigger a follow-up read.</summary>
public sealed class VenueSnapshotSession : IDisposable
{
  private readonly object _gate = new();
  private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(1);
  private readonly HashSet<Guid> _changed = [];
  private readonly IVenueSubscription _subscription;
  private readonly CancellationTokenSource _stop = new();
  private readonly CancellationToken _token;
  private readonly ITimer _reconcile;
  private bool _resync;
  private bool _disposed;

  public VenueSnapshotSession(IVenueUpdates updates)
  {
    _token = _stop.Token;
    _subscription = updates.Subscribe(Request);
    var interval = TimeSpan.FromMinutes(1);
    _reconcile = TimeProvider.System.CreateTimer(_ => Request(null), null, interval, interval);
    Request(null);
  }

  public void Watch(IEnumerable<Guid> venueIds) => _subscription.Watch(venueIds);

  public void Request(Guid? venueId)
  {
    lock (_gate)
    {
      if (_disposed)
      {
        return;
      }

      if (venueId is Guid id)
      {
        _changed.Add(id);
      }
      else
      {
        _resync = true;
      }
      _wake.Writer.TryWrite(true);
    }
  }

  /// <summary>Called on the UI thread so the snapshot is applied on the same synchronization context.</summary>
  public async Task RunAsync(Func<IReadOnlySet<Guid>?, CancellationToken, Task> refresh)
  {
    try
    {
      while (await _wake.Reader.WaitToReadAsync(_token))
      {
        IReadOnlySet<Guid>? changed;
        lock (_gate)
        {
          _wake.Reader.TryRead(out _);
          changed = _resync ? null : new HashSet<Guid>(_changed);
          _changed.Clear();
          _resync = false;
        }
        _token.ThrowIfCancellationRequested();
        try { await refresh(changed, _token); }
        catch (HttpRequestException) { /* Retry on the next invalidation or reconciliation. */ }
        catch (OperationCanceledException) when (!_token.IsCancellationRequested) { /* HTTP timeout. */ }
      }
    }
    catch (OperationCanceledException) when (_token.IsCancellationRequested) { }
  }

  public void Dispose()
  {
    lock (_gate)
    {
      if (_disposed)
      {
        return;
      }

      _disposed = true;
    }
    _subscription.Dispose();
    _reconcile.Dispose();
    _stop.Cancel();
    _wake.Writer.TryComplete();
    _stop.Dispose();
  }
}
