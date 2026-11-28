namespace Cozy.Social.Capacity;

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Npgsql;

public static class RuntimeBroker
{
  public static async Task<int> RunAsync(CapacityOptions requested, CancellationToken ct)
  {
    if (!OperatingSystem.IsWindows()) throw new InvalidOperationException("Capacity process broker supports Windows .NET nodes.");
    foreach (var port in new[] { 53401, 53402, 53700, 53701, 57681, 57682, 57683, 57684, 57685 })
    {
      var listener = new TcpListener(IPAddress.Loopback, port);
      try { listener.Start(); }
      finally { listener.Stop(); }
    }
    var execution = Guid.NewGuid();
    var suffix = execution.ToString("N")[..12];
    var output = Path.Combine(requested.OutputDirectory, suffix);
    Directory.CreateDirectory(output);
    var privateDirectory = Path.Combine(output, "private");
    Directory.CreateDirectory(privateDirectory);
    var options = requested with
    {
      OutputDirectory = output, TopologyFile = Path.Combine(output, "topology.json"),
      Apis = [new Uri("https://localhost:53701")]
    };
    await ProtectAsync(privateDirectory, ct);
    var tls = Path.Combine(privateDirectory, "tls");
    var keys = Path.Combine(privateDirectory, "data-protection");
    var media = Path.Combine(privateDirectory, "media");
    Directory.CreateDirectory(tls); Directory.CreateDirectory(keys); Directory.CreateDirectory(media);
    using var rsa = RSA.Create(2048);
    var certificateRequest = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    var names = new SubjectAlternativeNameBuilder();
    names.AddDnsName("localhost"); names.AddIpAddress(IPAddress.Loopback);
    certificateRequest.CertificateExtensions.Add(names.Build());
    certificateRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
    using var certificate = certificateRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(7));
    await File.WriteAllTextAsync(Path.Combine(tls, "certificate.pem"), certificate.ExportCertificatePem(), ct);
    await File.WriteAllTextAsync(Path.Combine(tls, "key.pem"), rsa.ExportPkcs8PrivateKeyPem(), ct);
    var pfxPassword = Secret();
    await File.WriteAllBytesAsync(Path.Combine(tls, "upstream.pfx"), certificate.Export(X509ContentType.Pfx, pfxPassword), ct);
    Set("Kestrel__Certificates__Default__Path", Path.GetFullPath(Path.Combine(tls, "upstream.pfx")));
    Set("Kestrel__Certificates__Default__Password", pfxPassword);
    var pgPassword = Secret();
    var redisPassword = Secret();
    var rabbitPassword = Secret();
    var database = $"cozy_social_capacity_{suffix}";
    Set("COZY_CAPACITY_EXECUTION", execution.ToString("N"));
    Set("COZY_CAPACITY_SUFFIX", suffix); Set("COZY_CAPACITY_DB", database);
    Set("COZY_CAPACITY_PG_PASSWORD", pgPassword); Set("COZY_CAPACITY_REDIS_PASSWORD", redisPassword);
    Set("COZY_CAPACITY_RABBIT_PASSWORD", rabbitPassword); Set("COZY_CAPACITY_TLS_DIRECTORY", Path.GetFullPath(tls));
    Set("COZY_SOCIAL_CAPACITY_TLS_SHA256", Convert.ToHexStringLower(SHA256.HashData(certificate.RawData)));
    Set("COZY_SOCIAL_CAPACITY_DATABASE", new NpgsqlConnectionStringBuilder
    {
      Host = "127.0.0.1", Port = 57681, Database = database, Username = "cozy_capacity", Password = pgPassword,
      MaxPoolSize = 200, Timeout = 10, CommandTimeout = 30, Pooling = true
    }.ConnectionString);
    Set("COZY_SOCIAL_CAPACITY_JWT_KEY", Secret()); Set("COZY_SOCIAL_CAPACITY_JWT_ISSUER", $"cozy-capacity-{suffix}");
    Set("COZY_SOCIAL_CAPACITY_JWT_AUDIENCE", "cozy-capacity-isolated-actors");
    Set("COZY_SOCIAL_CAPACITY_FIXTURE", Path.Combine(output, "fixture.json"));
    Set("ConnectionStrings__Cozy", Fixture.OwnedDatabase());
    Set("ConnectionStrings__SocialRedis", $"127.0.0.1:57682,password={redisPassword},abortConnect=false");
    Set("Jwt__Key", Fixture.Required("COZY_SOCIAL_CAPACITY_JWT_KEY"));
    Set("Jwt__Issuer", Fixture.Required("COZY_SOCIAL_CAPACITY_JWT_ISSUER"));
    Set("Jwt__Audience", Fixture.Required("COZY_SOCIAL_CAPACITY_JWT_AUDIENCE"));
    Set("Social__ReplicaCount", "2"); Set("Social__ApplicationName", $"cozy-social-capacity-{suffix}");
    Set("DataProtection__KeyRingPath", Path.GetFullPath(keys)); Set("Media__Root", Path.GetFullPath(media));
    Set("Media__RabbitMq", $"amqp://cozy_capacity:{rabbitPassword}@127.0.0.1:57683/");
    Set("ASPNETCORE_ENVIRONMENT", "Capacity"); Set("DOTNET_ENVIRONMENT", "Capacity");
    Set("OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:57684");
    Set("OTEL_EXPORTER_OTLP_PROTOCOL", "grpc"); Set("OTEL_METRIC_EXPORT_INTERVAL", "10000");
    Set("OTEL_TRACES_SAMPLER", "always_off"); Set("Logging__LogLevel__Default", "Error");
    Set("NO_PROXY", "localhost,127.0.0.1,::1,host.docker.internal");
    Set("no_proxy", "localhost,127.0.0.1,::1,host.docker.internal");
    var dotnet = Environment.ProcessPath ?? throw new InvalidOperationException("Runtime executable is missing.");
    if (!dotnet.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
      dotnet = Path.Combine(Fixture.Required("DOTNET_ROOT"), "dotnet.exe");
    var sourceApi = Path.GetFullPath(CapacityOptions.OwnedPath(
      Environment.GetEnvironmentVariable("COZY_SOCIAL_CAPACITY_API_BINARY_DIRECTORY") ??
      "src\\server\\Cozy.Api\\bin\\Release\\net10.0"));
    var sourceWorker = Path.GetFullPath(CapacityOptions.OwnedPath(
      Environment.GetEnvironmentVariable("COZY_SOCIAL_CAPACITY_WORKER_BINARY_DIRECTORY") ??
      "src\\server\\Cozy.Workers.Media\\bin\\Release\\net10.0"));
    if (!File.Exists(Path.Combine(sourceApi, "Cozy.Api.dll")) || !File.Exists(Path.Combine(sourceWorker, "Cozy.Workers.Media.dll")))
      throw new InvalidOperationException("Release API and media worker must already be built.");
    var assembly = Path.GetFullPath(Path.Combine(output, "runtime-api", "Cozy.Api.dll"));
    var worker = Path.GetFullPath(Path.Combine(output, "runtime-media-worker", "Cozy.Workers.Media.dll"));
    CopyRuntime(sourceApi, Path.GetDirectoryName(assembly)!);
    CopyRuntime(sourceWorker, Path.GetDirectoryName(worker)!);
    var nodes = new List<OwnedNode>();
    var compose = new[] { "compose", "--file", "deploy\\social\\compose.capacity.yaml" };
    var dependencies = new[] { "postgres", "redis", "rabbit", "telemetry", "proxy" }
      .Select(role => $"cozy-social-capacity-{suffix}-{role}").ToArray();
    var startedCompose = false;
    try
    {
      startedCompose = true;
      await OwnedRuntime.CommandAsync("docker", [.. compose, "up", "-d", "--quiet-pull"], ct);
      await WaitDatabaseAsync(ct);
      await Fixture.SeedAsync(options, ct);
      for (var index = 0; index < 2; index++)
        nodes.Add(await OwnedRuntime.StartNodeAsync("api", dotnet, assembly, $"https://0.0.0.0:{53401 + index}",
          Environment.CurrentDirectory, execution, ct));
      nodes.Add(await OwnedRuntime.StartNodeAsync("media-worker", dotnet, worker, "",
        Environment.CurrentDirectory, execution, ct));
      var recordedNodes = nodes.Select(node => node.Role == "api" ?
        node with { Url = node.Url.Replace("0.0.0.0", "127.0.0.1", StringComparison.Ordinal) } : node).ToArray();
      var totalMemory = long.Parse((await OwnedRuntime.CommandAsync("powershell.exe",
        ["-NoProfile", "-NonInteractive", "-Command", "(Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory"], ct)).Trim());
      var physicalCores = int.Parse((await OwnedRuntime.CommandAsync("powershell.exe",
        ["-NoProfile", "-NonInteractive", "-Command", "(Get-CimInstance Win32_Processor | Measure-Object NumberOfCores -Sum).Sum"], ct)).Trim());
      var dockerHardware = (await OwnedRuntime.CommandAsync("docker",
        ["info", "--format", "{{.MemTotal}} {{.NCPU}}"], ct)).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
      var topology = new RuntimeTopology(execution, database, dependencies[1], dependencies, recordedNodes,
        options.Apis.Select(uri => uri.AbsoluteUri).ToArray(), "http://127.0.0.1:57685/metrics",
        true, "WebSockets;skipNegotiation=true", "one persistent WebSocket pinned per node; no HTTP cookie affinity",
        "TLS1.2/1.3; isolated self-signed localhost certificate with exact SHA256 pin",
        Environment.ProcessorCount, totalMemory, RuntimeInformation.OSDescription,
        ["load agent and two API processes share this physical Windows host",
         "dependencies/proxy share Docker Desktop Linux VM with other unrelated workloads; no unrelated containers changed"],
        physicalCores, long.Parse(dockerHardware[0]), int.Parse(dockerHardware[1]));
      await File.WriteAllTextAsync(options.TopologyFile, JsonSerializer.Serialize(topology, Fixture.Json), ct);
      using var http = Program.Http();
      foreach (var node in recordedNodes.Where(node => node.Role == "api"))
        await FaultWorkload.WaitReadyAsync(http, new(node.Url), ct);
      await FaultWorkload.WaitReadyAsync(http, options.Apis[0], ct);
      await Task.Delay(TimeSpan.FromSeconds(15), ct);
      Console.WriteLine($"Owned isolated runtime={suffix}; topology={options.TopologyFile}; CPU={Environment.ProcessorCount}; load collocated=true; TLS pinned=true.");
      var arguments = new List<string>
      {
        typeof(Program).Assembly.Location, "--isolated", "--api", options.Apis[0].AbsoluteUri,
        "--scenario", options.Scenario, "--connections", options.Connections.ToString(),
        "--messages-per-second", options.MessagesPerSecond.ToString(),
        "--warmup-seconds", ((int)options.Warmup.TotalSeconds).ToString(),
        "--duration-seconds", ((int)options.Duration.TotalSeconds).ToString(),
        "--read-interval-seconds", options.ReadIntervalSeconds.ToString(),
        "--output", options.OutputDirectory, "--topology", options.TopologyFile
      };
      if (options.Smoke) arguments.Add("--smoke");
      var processStart = new ProcessStartInfo(dotnet) { UseShellExecute = false, WorkingDirectory = Environment.CurrentDirectory };
      foreach (var argument in arguments) processStart.ArgumentList.Add(argument);
      using var load = Process.Start(processStart) ?? throw new InvalidOperationException("Owned load process did not start.");
      try
      {
        await load.WaitForExitAsync(ct);
        return load.ExitCode;
      }
      finally
      {
        if (!load.HasExited) { load.Kill(entireProcessTree: false); await load.WaitForExitAsync(); }
      }
    }
    finally
    {
      if (File.Exists(options.TopologyFile))
      {
        var updated = JsonSerializer.Deserialize<RuntimeTopology>(await File.ReadAllTextAsync(options.TopologyFile), Fixture.Json);
        if (updated?.ExecutionId == execution) nodes = updated.Nodes.ToList();
      }
      var stopped = new List<int>();
      foreach (var node in nodes)
      {
        try
        {
          await OwnedRuntime.StopNodeAsync(node, execution, CancellationToken.None);
          stopped.Add(node.ProcessId);
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
      }
      if (startedCompose)
        await OwnedRuntime.CommandAsync("docker", [.. compose, "down", "--remove-orphans"], CancellationToken.None);
      await File.WriteAllTextAsync(Path.Combine(output, "cleanup.json"), JsonSerializer.Serialize(new
      {
        executionId = execution, ownedProcessIdsStopped = stopped, ownedDependencyContainersStopped = dependencies,
        databaseAndBrokerVolumesRetained = true, unrelatedResourcesTouched = false
      }, Fixture.Json));
      File.Delete(Path.Combine(tls, "key.pem")); File.Delete(Path.Combine(tls, "certificate.pem"));
      File.Delete(Path.Combine(tls, "upstream.pfx"));
    }
  }

  private static string Secret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
  private static void CopyRuntime(string source, string target)
  {
    Directory.CreateDirectory(target);
    foreach (var file in Directory.EnumerateFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
    foreach (var directory in Directory.EnumerateDirectories(source))
      CopyRuntime(directory, Path.Combine(target, Path.GetFileName(directory)));
  }
  private static void Set(string key, string value) => Environment.SetEnvironmentVariable(key, value);
  private static async Task ProtectAsync(string directory, CancellationToken ct) =>
    _ = await OwnedRuntime.CommandAsync("icacls",
      [Path.GetFullPath(directory), "/inheritance:r", "/grant:r", $"{Environment.UserName}:(OI)(CI)F"], ct);
  private static async Task WaitDatabaseAsync(CancellationToken ct)
  {
    var started = Stopwatch.GetTimestamp();
    while (Stopwatch.GetElapsedTime(started) < TimeSpan.FromMinutes(2))
    {
      try
      {
        await using var connection = new NpgsqlConnection(Fixture.OwnedDatabase());
        await connection.OpenAsync(ct);
        return;
      }
      catch (NpgsqlException) { await Task.Delay(TimeSpan.FromSeconds(1), ct); }
    }
    throw new InvalidOperationException("Owned PostgreSQL did not become ready.");
  }
}
