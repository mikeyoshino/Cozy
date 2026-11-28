namespace Cozy.Social.Capacity;

using System.Globalization;

public sealed record VmMemoryHeadroom(long TotalBytes, long AvailableBytes, bool Complete);

public static class MemoryHeadroom
{
  public static VmMemoryHeadroom Parse(string procMemInfo)
  {
    long? total = null, available = null;
    foreach (var line in procMemInfo.Split('\n'))
    {
      var fields = line.Split([' ', '\t', ':'], StringSplitOptions.RemoveEmptyEntries);
      if (fields.Length != 3 || fields[2] != "kB" ||
          !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var kib) ||
          kib > long.MaxValue / 1024) continue;
      if (fields[0] == "MemTotal") total = kib * 1024;
      if (fields[0] == "MemAvailable") available = kib * 1024;
    }
    return new(total ?? 0, available ?? 0,
      total > 0 && available is >= 0 && available <= total);
  }
}
