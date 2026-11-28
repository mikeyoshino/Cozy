namespace Cozy.Social.Capacity;

using System.Globalization;

public sealed record ApiMetricSet(Dictionary<string, Dictionary<string, double>> Nodes, bool Complete);

public static class ApiTelemetry
{
  public static ApiMetricSet Parse(string text, string[] nodes, DateTimeOffset now)
  {
    var readings = nodes.ToDictionary(node => node, _ => new Dictionary<string, double>());
    var valid = nodes.Length > 0;
    foreach (var line in text.Split('\n'))
    {
      if (!line.StartsWith("process_runtime_dotnet_", StringComparison.Ordinal) &&
          !line.StartsWith("dotnet_gc_", StringComparison.Ordinal) &&
          !line.StartsWith("dotnet_process_", StringComparison.Ordinal)) continue;
      var brace = line.IndexOf('}');
      var nameEnd = line.IndexOf('{');
      if (brace < 0 || nameEnd <= 0) continue;
      var node = nodes.FirstOrDefault(candidate => line[..brace].Contains(
        $"cozy_capacity_node=\"{candidate}\"", StringComparison.Ordinal));
      if (node is null) continue;
      var fields = line[(brace + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
      if (fields.Length != 2 ||
          !double.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
          !double.IsFinite(number) || number < 0 ||
          !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp) ||
          timestamp < now.AddSeconds(-45).ToUnixTimeMilliseconds() || timestamp > now.AddSeconds(5).ToUnixTimeMilliseconds())
      {
        valid = false;
        continue;
      }
      var name = line[..nameEnd];
      readings[node][name] = readings[node].GetValueOrDefault(name) + number;
      valid &= double.IsFinite(readings[node][name]);
    }
    foreach (var metrics in readings.Values)
    {
      var names = metrics.Keys.ToArray();
      valid &= names.Any(name => name.Contains("gc_collection", StringComparison.Ordinal)) &&
        names.Any(name => name.Contains("gc_", StringComparison.Ordinal) && name.Contains("heap", StringComparison.Ordinal) && name.Contains("size", StringComparison.Ordinal)) &&
        names.Any(name => name.Contains("gc_allocations", StringComparison.Ordinal) ||
          name.Contains("heap_total_allocated", StringComparison.Ordinal) || name.Contains("gc_heap_allocated", StringComparison.Ordinal));
    }
    return new(readings, valid);
  }
}
