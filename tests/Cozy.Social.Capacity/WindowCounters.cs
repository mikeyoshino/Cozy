namespace Cozy.Social.Capacity;

using System.Diagnostics;

public sealed class WindowCounters(TimeSpan duration, int initialOnline, long startedAt, long frequency)
{
  private readonly object _gate = new();
  private readonly long[] _ack = new long[Size(duration, frequency)];
  private readonly long[] _errors = new long[Size(duration, frequency)];
  private readonly int[] _minimum = new int[Size(duration, frequency)];
  private int _lastIndex = -1;
  private int _lastOnline = initialOnline;
  public int Count => _ack.Length;
  public long StartedAt => startedAt;
  public double ElapsedSeconds(long now) => (now - startedAt) / (double)frequency;
  public void Acknowledge(long now) { lock (_gate) { var index = Index(now); if (index >= 0) _ack[index]++; } }
  public void Error(long now) { lock (_gate) { var index = Index(now); if (index >= 0) _errors[index]++; } }
  public void Online(int count, long now)
  {
    lock (_gate)
    {
      Advance(now);
      var index = Index(now);
      if (index >= 0) _minimum[index] = Math.Min(_minimum[index], count);
      _lastOnline = count;
    }
  }
  public void Finish(long now) { lock (_gate) Advance(now); }
  public (long Accepted, long Errors, int MinimumOnline) Snapshot(int minute)
  {
    lock (_gate) return (_ack[minute], _errors[minute], _minimum[minute]);
  }
  public TimeSpan Duration(int minute) => TimeSpan.FromSeconds(Math.Min(60, duration.TotalSeconds - minute * 60));
  private int Index(long now)
  {
    var elapsed = ElapsedSeconds(now);
    return elapsed < 0 || elapsed >= duration.TotalSeconds ? -1 : (int)(elapsed / 60);
  }
  private void Advance(long now)
  {
    var elapsed = ElapsedSeconds(now);
    if (elapsed < 0) return;
    var index = Math.Min(Count - 1, (int)(elapsed / 60));
    while (_lastIndex < index) _minimum[++_lastIndex] = _lastOnline;
  }
  private static int Size(TimeSpan duration, long frequency)
  {
    if (duration <= TimeSpan.Zero || duration > TimeSpan.FromDays(1))
      throw new ArgumentOutOfRangeException(nameof(duration));
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frequency);
    return (int)Math.Ceiling(duration.TotalMinutes);
  }
}
