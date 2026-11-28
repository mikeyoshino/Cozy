namespace Cozy.Social.Capacity;

using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Text.Json;
using Npgsql;

public sealed record ProcessResources(string Role, int ProcessId, double CpuSeconds, long ResidentBytes, int Threads);
public sealed record ResourceSample(DateTimeOffset At, ProcessResources[] Processes, long HarnessManagedBytes,
  int[] HarnessGcCollections, Dictionary<string, double> ApiRuntimeMetrics, JsonElement[] Containers,
  long DatabaseBytes, long DatabaseConnections, long OutboxPending, long OutboxTerminal,
  double OutboxOldestSeconds, long HostNetworkReceivedBytes, long HostNetworkSentBytes, bool Complete,
  Dictionary<string, long> Redis, Dictionary<string, Dictionary<string, double>> ApiInstances,
  long HostFreePhysicalMemoryBytes, long VmTotalMemoryBytes, long VmAvailableMemoryBytes);

public sealed class ResourceSampler(RuntimeTopology topology, HttpClient http)
{
  public async Task<ResourceSample> SampleAsync(CancellationToken ct)
  {
    var processes = new List<ProcessResources>();
    var complete = true;
    foreach (var node in topology.Nodes)
    {
      try
      {
        using var process = Process.GetProcessById(node.ProcessId);
        process.Refresh();
        processes.Add(new(node.Role, node.ProcessId, process.TotalProcessorTime.TotalSeconds,
          process.WorkingSet64, process.Threads.Count));
      }
      catch (ArgumentException) { complete = false; }
    }
    using (var harness = Process.GetCurrentProcess())
      processes.Add(new("load-agent", harness.Id, harness.TotalProcessorTime.TotalSeconds, harness.WorkingSet64, harness.Threads.Count));
    var metrics = new Dictionary<string, double>();
    var perApi = new Dictionary<string, Dictionary<string, double>>();
    try
    {
      var text = await http.GetStringAsync(topology.MetricsEndpoint, ct);
      var parsed = ApiTelemetry.Parse(text, topology.Nodes.Where(node => node.Role == "api")
        .Select(node => $"api-{new Uri(node.Url).Port}").ToArray(), DateTimeOffset.UtcNow);
      perApi = parsed.Nodes;
      foreach (var instance in perApi.Values)
        foreach (var (name, value) in instance) metrics[name] = metrics.GetValueOrDefault(name) + value;
      complete &= parsed.Complete;
    }
    catch (HttpRequestException) { complete = false; }
    JsonElement[] containers = [];
    try
    {
      var output = await OwnedRuntime.CommandAsync("docker",
        ["stats", "--no-stream", "--format", "{{json .}}", .. topology.DependencyContainers], ct);
      containers = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line =>
        JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
      complete &= containers.Length == topology.DependencyContainers.Length;
    }
    catch (InvalidOperationException) { complete = false; }
    long hostFree = 0;
    VmMemoryHeadroom vm = new(0, 0, false);
    try
    {
      var host = await OwnedRuntime.CommandAsync("powershell.exe",
        ["-NoProfile", "-NonInteractive", "-Command", "(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory"], ct);
      hostFree = checked(long.Parse(host.Trim(), CultureInfo.InvariantCulture) * 1024);
      var memInfo = await OwnedRuntime.CommandAsync("docker",
        ["exec", topology.RedisContainer, "cat", "/proc/meminfo"], ct);
      vm = MemoryHeadroom.Parse(memInfo);
      complete &= hostFree >= 0 && hostFree <= topology.HostMemoryBytes && vm.Complete;
    }
    catch (Exception error) when (error is InvalidOperationException or FormatException or OverflowException)
    {
      complete = false;
    }
    var redis = new Dictionary<string, long>();
    try
    {
      var info = await OwnedRuntime.CommandAsync("docker", ["exec", topology.RedisContainer, "sh", "-c",
        "REDISCLI_AUTH=\"$REDIS_PASSWORD\" redis-cli --no-auth-warning INFO"], ct);
      var allowed = new HashSet<string>(StringComparer.Ordinal)
      {
        "connected_clients", "blocked_clients", "used_memory", "used_memory_peak",
        "total_commands_processed", "instantaneous_ops_per_sec", "rejected_connections",
        "total_error_replies", "pubsub_channels", "pubsub_patterns", "aof_enabled",
        "total_net_input_bytes", "total_net_output_bytes"
      };
      foreach (var line in info.Split('\n', StringSplitOptions.TrimEntries))
      {
        var colon = line.IndexOf(':');
        if (colon <= 0 || !allowed.Contains(line[..colon])) continue;
        if (long.TryParse(line.AsSpan(colon + 1), out var value)) redis[line[..colon]] = value;
      }
      complete &= redis.ContainsKey("used_memory") && redis.ContainsKey("connected_clients");
    }
    catch (InvalidOperationException) { complete = false; }
    await using var db = new NpgsqlConnection(Fixture.OwnedDatabase());
    await db.OpenAsync(ct);
    await using var command = new NpgsqlCommand("""
      SELECT pg_database_size(current_database()),
        (SELECT count(*) FROM pg_stat_activity WHERE datname = current_database()),
        (SELECT count(*) FROM chat_outbox WHERE published_at IS NULL AND terminal_code IS NULL),
        (SELECT count(*) FROM chat_outbox WHERE terminal_code IS NOT NULL),
        COALESCE((SELECT extract(epoch FROM now() - min(created_at)) FROM chat_outbox
          WHERE published_at IS NULL AND terminal_code IS NULL), 0)::double precision
      """, db);
    await using var reader = await command.ExecuteReaderAsync(ct);
    await reader.ReadAsync(ct);
    long received = 0, sent = 0;
    foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
    {
      var statistics = nic.GetIPStatistics();
      received += statistics.BytesReceived;
      sent += statistics.BytesSent;
    }
    return new(DateTimeOffset.UtcNow, processes.ToArray(), GC.GetTotalMemory(false),
      [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)], metrics, containers,
      reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3), reader.GetDouble(4),
      received, sent, complete, redis, perApi, hostFree, vm.TotalBytes, vm.AvailableBytes);
  }
}
