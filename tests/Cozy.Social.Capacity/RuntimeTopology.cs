namespace Cozy.Social.Capacity;

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

public sealed record OwnedNode(int ProcessId, long StartedUtcTicks, string Url, string AssemblyPath,
  string AssemblySha256, string DotnetPath, string WorkingDirectory, string OwnershipArgument, string Role);
public sealed record RuntimeTopology(Guid ExecutionId, string DatabaseName, string RedisContainer,
  string[] DependencyContainers, OwnedNode[] Nodes, string[] TrafficEndpoints, string MetricsEndpoint,
  bool LoadAgentsCollocated, string Transport, string Affinity, string TlsMode, int LogicalProcessors,
  long HostMemoryBytes, string OperatingSystem, string[] SharedResources,
  int PhysicalCpuCores = 0, long DockerMemoryBytes = 0, int DockerLogicalProcessors = 0);

public static class OwnedRuntime
{
  public static async Task<RuntimeTopology> LoadAsync(CapacityOptions options, CancellationToken ct)
  {
    var path = CapacityOptions.OwnedPath(options.TopologyFile);
    var topology = JsonSerializer.Deserialize<RuntimeTopology>(await File.ReadAllTextAsync(path, ct), Fixture.Json)
      ?? throw new InvalidDataException("Owned runtime topology is missing.");
    if (topology.ExecutionId == Guid.Empty || !topology.DatabaseName.StartsWith("cozy_social_capacity_", StringComparison.Ordinal) ||
        topology.Nodes.Count(node => node.Role == "api") < 2 ||
        !topology.RedisContainer.StartsWith("cozy-social-capacity-", StringComparison.Ordinal) ||
        topology.DependencyContainers.Any(name => !name.StartsWith("cozy-social-capacity-", StringComparison.Ordinal)) ||
        !options.Apis.All(api => topology.TrafficEndpoints.Contains(api.AbsoluteUri, StringComparer.Ordinal)) ||
        topology.Transport != "WebSockets;skipNegotiation=true")
      throw new InvalidDataException("The traffic target is not a complete recorded isolated runtime topology.");
    var db = new Npgsql.NpgsqlConnectionStringBuilder(Fixture.OwnedDatabase());
    if (db.Database != topology.DatabaseName)
      throw new InvalidDataException("The isolated topology and workload database differ.");
    foreach (var node in topology.Nodes) await ValidateProcessAsync(node, topology.ExecutionId, ct);
    foreach (var container in topology.DependencyContainers)
    {
      var label = await CommandAsync("docker", ["inspect", "--format",
        "{{index .Config.Labels \"cozy.social.capacity.execution\"}}", container], ct);
      if (label.Trim() != topology.ExecutionId.ToString("N"))
        throw new InvalidOperationException("Dependency ownership label does not match this isolated execution.");
    }
    return topology;
  }

  public static async Task ValidateProcessAsync(OwnedNode node, Guid executionId, CancellationToken ct)
  {
    if (node.ProcessId <= 0 || node.OwnershipArgument != $"--Social:CapacityOwnership={executionId:N}" ||
        !Path.IsPathFullyQualified(node.AssemblyPath) || !Path.IsPathFullyQualified(node.DotnetPath) ||
        !Path.IsPathFullyQualified(node.WorkingDirectory) ||
        (node.Role == "api" && (!Uri.TryCreate(node.Url, UriKind.Absolute, out var uri) || !uri.IsLoopback ||
          !node.AssemblyPath.EndsWith("\\Cozy.Api.dll", StringComparison.OrdinalIgnoreCase))))
      throw new InvalidDataException("Fault process is not a recorded owned API executable.");
    using var process = Process.GetProcessById(node.ProcessId);
    if (process.StartTime.ToUniversalTime().Ticks != node.StartedUtcTicks || process.HasExited ||
        !string.Equals(process.ProcessName, "dotnet", StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(process.MainModule?.FileName, node.DotnetPath, StringComparison.OrdinalIgnoreCase))
      throw new InvalidOperationException("Owned process identity no longer matches the recorded execution.");
    await using var assembly = File.OpenRead(node.AssemblyPath);
    if (Convert.ToHexStringLower(await SHA256.HashDataAsync(assembly, ct)) != node.AssemblySha256)
      throw new InvalidOperationException("The measured executable changed after owned runtime startup.");
    if (OperatingSystem.IsWindows())
    {
      var command = await CommandAsync("powershell.exe",
        ["-NoProfile", "-NonInteractive", "-Command",
         $"(Get-CimInstance Win32_Process -Filter 'ProcessId={node.ProcessId}').CommandLine"], ct);
      if (!command.Contains(node.OwnershipArgument, StringComparison.Ordinal) ||
          !command.Contains(node.AssemblyPath, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("The operating-system command line does not prove capacity process ownership.");
    }

    else throw new InvalidOperationException("This process fault broker requires Windows ownership verification.");
  }

  public static async Task StopNodeAsync(OwnedNode node, Guid executionId, CancellationToken ct)
  {
    using var process = Process.GetProcessById(node.ProcessId);
    _ = process.Handle;
    await ValidateProcessAsync(node, executionId, ct);
    if (process.HasExited || process.StartTime.ToUniversalTime().Ticks != node.StartedUtcTicks)
      throw new InvalidOperationException("Owned process exited before its verified termination.");
    process.Kill(entireProcessTree: false);
    await process.WaitForExitAsync(ct);
  }

  public static async Task<string> CommandAsync(string executable, IEnumerable<string> arguments, CancellationToken ct)
  {
    var start = new ProcessStartInfo(executable)
    {
      RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true
    };
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new InvalidOperationException("Owned runtime command did not start.");
    var stdout = process.StandardOutput.ReadToEndAsync(ct);
    var stderr = process.StandardError.ReadToEndAsync(ct);
    try { await process.WaitForExitAsync(ct); }
    catch (OperationCanceledException)
    {
      if (!process.HasExited) { process.Kill(entireProcessTree: false); await process.WaitForExitAsync(CancellationToken.None); }
      throw;
    }
    var output = await stdout;
    _ = await stderr;
    if (process.ExitCode != 0)
      throw new RuntimeCommandException(Path.GetFileName(executable), process.ExitCode);
    return output;
  }

  public sealed class RuntimeCommandException(string executable, int exitCode) : InvalidOperationException("Owned runtime command failed.")
  {
    public string Executable { get; } = executable;
    public int ExitCode { get; } = exitCode;
  }

  public static async Task<OwnedNode> StartNodeAsync(string role, string dotnet, string assembly, string url,
    string directory, Guid executionId, CancellationToken ct)
  {
    await using var file = File.OpenRead(assembly);
    var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct));
    ct.ThrowIfCancellationRequested();
    var start = new ProcessStartInfo(dotnet)
    {
      WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
      RedirectStandardOutput = true, RedirectStandardError = true
    };
    start.ArgumentList.Add(assembly);
    var marker = $"--Social:CapacityOwnership={executionId:N}";
    start.ArgumentList.Add(marker);
    start.Environment["OTEL_RESOURCE_ATTRIBUTES"] = role == "api"
      ? $"cozy.capacity.node=api-{new Uri(url).Port}" : "cozy.capacity.node=media-worker";
    if (role == "api")
    {
      start.ArgumentList.Add("--urls");
      start.ArgumentList.Add(url.Replace("127.0.0.1", "0.0.0.0", StringComparison.Ordinal));
    }
    var process = Process.Start(start) ?? throw new InvalidOperationException("Owned capacity node did not start.");
    // Console is drained, not persisted: unexpected third-party startup messages can contain private configuration.
    _ = DrainAsync(process.StandardOutput);
    _ = DrainAsync(process.StandardError);
    return new(process.Id, process.StartTime.ToUniversalTime().Ticks, url, assembly, hash, dotnet, directory, marker, role);
  }

  private static async Task DrainAsync(StreamReader reader)
  {
    try { while (await reader.ReadLineAsync() is not null) { } }
    catch (IOException) { }
  }
}
