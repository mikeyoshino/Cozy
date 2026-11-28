namespace Cozy.Mobile.Core.Social;

public sealed class SessionImageCache(SocialSession session)
{
  private readonly object _gate = new();
  private readonly Dictionary<Guid, byte[]> _images = [];
  private long _generation = -1, _revision;
  public void Clear() { lock (_gate) { _images.Clear(); _revision++; } }
  public async Task<byte[]> GetAsync(Guid image, CancellationToken pageLifetime, CancellationToken bubbleLifetime,
    Func<CancellationToken, Task<byte[]>> load)
  {
    var generation = session.Generation;
    using var linked = CancellationTokenSource.CreateLinkedTokenSource(pageLifetime, bubbleLifetime, session.Lifetime);
    var ct = linked.Token;
    ct.ThrowIfCancellationRequested();
    long revision;
    lock (_gate)
    {
      if (_generation != generation) { _images.Clear(); _revision++; _generation = generation; }
      revision = _revision;
      if (_images.TryGetValue(image, out var cached)) return cached;
    }
    var bytes = await load(ct).WaitAsync(ct);
    ct.ThrowIfCancellationRequested();
    lock (_gate)
    {
      if (!session.Current(generation) || revision != _revision) throw new OperationCanceledException(ct);
      if (_images.Count >= 20) _images.Remove(_images.Keys.First());
      _images[image] = bytes;
    }
    return bytes;
  }
}
