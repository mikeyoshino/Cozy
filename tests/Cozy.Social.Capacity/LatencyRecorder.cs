namespace Cozy.Social.Capacity;

public sealed record LatencySummary(long Samples, double P50Ms, double P95Ms, double P99Ms, double MaximumMs);

public sealed class LatencyRecorder
{
  private const int Overflow = 60_001;
  private readonly long[] _buckets = new long[Overflow + 1];
  private long _samples;
  private long _maximumMicroseconds;

  public void Record(TimeSpan duration)
  {
    if (duration < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
    var milliseconds = duration.TotalMilliseconds;
    var bucket = milliseconds >= Overflow ? Overflow : (int)Math.Ceiling(milliseconds);
    Interlocked.Increment(ref _buckets[bucket]);
    Interlocked.Increment(ref _samples);
    var microseconds = duration.Ticks / TimeSpan.TicksPerMicrosecond;
    var current = Volatile.Read(ref _maximumMicroseconds);
    while (microseconds > current)
    {
      var observed = Interlocked.CompareExchange(ref _maximumMicroseconds, microseconds, current);
      if (observed == current) break;
      current = observed;
    }
  }

  public LatencySummary Snapshot()
  {
    var samples = Volatile.Read(ref _samples);
    var maximum = Volatile.Read(ref _maximumMicroseconds) / 1000d;
    return new(samples, Percentile(.5), Percentile(.95), Percentile(.99), maximum);

    double Percentile(double percentile)
    {
      if (samples == 0) return double.NaN;
      var threshold = (long)Math.Ceiling(samples * percentile);
      long cumulative = 0;
      for (var index = 0; index < _buckets.Length; index++)
      {
        cumulative += Volatile.Read(ref _buckets[index]);
        if (cumulative >= threshold) return index == Overflow ? maximum : Math.Min(index, maximum);
      }
      return maximum;
    }
  }
}
