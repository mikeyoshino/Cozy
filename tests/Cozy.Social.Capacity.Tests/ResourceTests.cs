namespace Cozy.Social.Capacity.Tests;

using Cozy.Social.Capacity;
using Xunit;

public sealed class ResourceTests
{
  [Fact]
  public void Owned_private_traffic_never_uses_an_ambient_intercepting_proxy()
  {
    using var handler = Program.Handler();
    Assert.False(handler.UseProxy);
  }

  [Fact]
  public void Complete_runtime_metrics_require_each_fresh_finite_api_instance_not_worker_only()
  {
    var now = DateTimeOffset.UtcNow;
    var apiOne = Metrics("api-53401", now);
    var apiTwo = Metrics("api-53402", now);
    var worker = Metrics("media-worker", now);
    Assert.False(ApiTelemetry.Parse(worker, ["api-53401", "api-53402"], now).Complete);
    Assert.False(ApiTelemetry.Parse(apiOne, ["api-53401", "api-53402"], now).Complete);
    Assert.True(ApiTelemetry.Parse(apiOne + apiTwo + worker, ["api-53401", "api-53402"], now).Complete);
    Assert.False(ApiTelemetry.Parse(apiOne + Metrics("api-53402", now.AddMinutes(-1)),
      ["api-53401", "api-53402"], now).Complete);
    Assert.False(ApiTelemetry.Parse((apiOne + apiTwo).Replace(" 10 ", " NaN "),
      ["api-53401", "api-53402"], now).Complete);
  }

  [Fact]
  public void Current_dotnet10_runtime_metric_names_are_recognized_without_weakening_freshness()
  {
    var now = DateTimeOffset.UtcNow;
    var text = Metrics("api-53401", now)
      .Replace("process_runtime_dotnet_gc_collections_count_total", "dotnet_gc_collections_total")
      .Replace("process_runtime_dotnet_gc_heap_size_bytes", "dotnet_gc_last_collection_heap_size_bytes")
      .Replace("process_runtime_dotnet_gc_allocations_size_bytes_total", "dotnet_gc_heap_allocated_bytes_total");
    Assert.True(ApiTelemetry.Parse(text, ["api-53401"], now).Complete);
    Assert.False(ApiTelemetry.Parse(text.Replace(" 10 ", " Infinity "), ["api-53401"], now).Complete);
  }

  private static string Metrics(string node, DateTimeOffset at) => string.Join('\n', new[]
  {
    "process_runtime_dotnet_gc_collections_count_total",
    "process_runtime_dotnet_gc_heap_size_bytes",
    "process_runtime_dotnet_gc_allocations_size_bytes_total"
  }.Select(name => $"{name}{{cozy_capacity_node=\"{node}\"}} 10 {at.ToUnixTimeMilliseconds()}")) + "\n";

  [Fact]
  public void Actual_vm_headroom_requires_available_memory_not_just_free_or_container_limits()
  {
    var parsed = MemoryHeadroom.Parse("MemTotal: 16384 kB\nMemFree: 32 kB\nMemAvailable: 4096 kB\nCached: 2048 kB\n");
    Assert.True(parsed.Complete);
    Assert.Equal(16_777_216, parsed.TotalBytes);
    Assert.Equal(4_194_304, parsed.AvailableBytes);
    Assert.False(MemoryHeadroom.Parse("MemTotal: 16384 kB\nMemFree: 32 kB\n").Complete);
    Assert.False(MemoryHeadroom.Parse("MemTotal: 1 kB\nMemAvailable: 2 kB\n").Complete);
  }
}
