namespace Cozy.Domain.Common;

public static class TimestampPrecision
{
  public static DateTimeOffset TruncateToMicroseconds(DateTimeOffset value) =>
    value.AddTicks(-(value.Ticks % TimeSpan.TicksPerMicrosecond));
}
