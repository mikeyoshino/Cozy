namespace Cozy.Social.Capacity;

using System.Diagnostics;

public sealed class ApiPool(Uri[] endpoints)
{
  private readonly HashSet<Uri> _unavailable = [];
  private readonly object _gate = new();
  public Uri[] Endpoints { get; } = endpoints;
  public void MarkDown(Uri endpoint) { lock (_gate) _unavailable.Add(endpoint); }
  public void MarkUp(Uri endpoint) { lock (_gate) _unavailable.Remove(endpoint); }
  public Uri Select(long ordinal, Uri? preferred = null)
  {
    lock (_gate)
    {
      if (preferred is not null && !_unavailable.Contains(preferred)) return preferred;
      var alive = Endpoints.Where(endpoint => !_unavailable.Contains(endpoint)).ToArray();
      if (alive.Length == 0) throw new InvalidOperationException("All owned capacity APIs are unavailable.");
      return alive[(int)((ulong)ordinal % (ulong)alive.Length)];
    }
  }
}

public sealed class OnlineTracker(int participants)
{
  private readonly bool[] _states = new bool[participants];
  private readonly object _gate = new();
  private int _count;
  private int _minimum;
  private WindowCounters? _windows;
  public int Count { get { lock (_gate) return _count; } }
  public int Minimum { get { lock (_gate) return _minimum; } }
  public void ResetMinimum() { lock (_gate) _minimum = _count; }
  public WindowCounters BeginWindows(TimeSpan duration, long startedAt)
  {
    lock (_gate)
    {
      _minimum = _count;
      return _windows = new(duration, _count, startedAt, Stopwatch.Frequency);
    }
  }
  public void Set(int participant, bool connected)
  {
    lock (_gate)
    {
      if (_states[participant] == connected) return;
      _states[participant] = connected;
      _count += connected ? 1 : -1;
      _minimum = Math.Min(_minimum, _count);
      _windows?.Online(_count, Stopwatch.GetTimestamp());
    }
  }
}

public sealed class ReadMarkerBudget(int writesPerSecond)
{
  private readonly object _gate = new();
  private long _second;
  private int _writes;
  private long _total;
  public long Total => Volatile.Read(ref _total);
  public bool TryReserve()
  {
    lock (_gate)
    {
      var second = Environment.TickCount64 / 1000;
      if (second != _second) { _second = second; _writes = 0; }
      if (_writes >= writesPerSecond) return false;
      _writes++;
      Interlocked.Increment(ref _total);
      return true;
    }
  }
}
