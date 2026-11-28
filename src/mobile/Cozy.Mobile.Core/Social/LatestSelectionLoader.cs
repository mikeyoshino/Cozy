namespace Cozy.Mobile.Core.Social;

public sealed class LatestSelectionLoader
{
  private readonly SemaphoreSlim _gate = new(1, 1);
  private readonly object _requests = new();
  private CancellationTokenSource? _current;
  public void Cancel() { lock (_requests) _current?.Cancel(); }
  public async Task RunAsync(CancellationToken lifetime, Func<CancellationToken, Task> load)
  {
    using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
    lock (_requests) { _current?.Cancel(); _current = request; }
    var entered = false;
    try
    {
      await _gate.WaitAsync(request.Token);
      entered = true;
      request.Token.ThrowIfCancellationRequested();
      await load(request.Token);
    }
    catch (OperationCanceledException) when (request.IsCancellationRequested) { }
    finally
    {
      lock (_requests) { if (ReferenceEquals(_current, request)) _current = null; }
      if (entered) _gate.Release();
    }
  }
}
