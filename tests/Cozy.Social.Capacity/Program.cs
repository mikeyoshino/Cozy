namespace Cozy.Social.Capacity;

using System.Diagnostics;
using System.Net.WebSockets;
using System.Text.Json;
using Cozy.Api.Identity;
using Cozy.Contracts.Features.Chat;

public static class Program
{
  private static readonly string Text = "capacity " + new string('x', 247);

  public static async Task<int> Main(string[] args)
  {
    using var lifetime = new CancellationTokenSource();
    CapacityOptions? configuration = null;
    Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; lifetime.Cancel(); };
    try
    {
      var broker = args.Contains("--broker", StringComparer.Ordinal);
      var options = CapacityOptions.Parse(args.Where(arg => arg != "--broker").ToArray(), Environment.GetEnvironmentVariable);
      configuration = options;
      Directory.CreateDirectory(options.OutputDirectory);
      if (broker) return await RuntimeBroker.RunAsync(options, lifetime.Token);
      if (options.SeedOnly)
      {
        var seeded = await Fixture.SeedAsync(options, lifetime.Token);
        Console.WriteLine($"Seeded {seeded.Participants.Length} owned capacity identities.");
        return 0;
      }
      if (options.Scenario == "media") return await MediaWorkload.RunAsync(options, lifetime.Token);
      var result = await ExecuteAsync(options, lifetime.Token);
      await SaveAsync(options, "result.json", result, lifetime.Token);
      Console.WriteLine($"Scenario={result.Scenario}; qualified={result.Qualified}; " +
        $"online-min={result.Measurement.MinimumHealthyConnections}; accepted/s={result.Measurement.AcceptedMessagesPerSecond:F2}; " +
        $"ack-p95-ms={result.Measurement.Acknowledgement.P95Ms:F1}; apply-delivery-p95-ms={result.Measurement.Delivery.P95Ms:F1}");
      foreach (var gate in result.FailedGates) Console.WriteLine($"Unqualified: {gate}");
      return result.Qualified || SmokePassed(result) ? 0 : 1;
    }
    catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
    {
      Console.Error.WriteLine("Capacity workload cancelled; no qualification claimed.");
      return 2;
    }
    catch (Exception error)
    {
      // Provider/configuration exception messages can contain private connection details.
      Console.Error.WriteLine($"Capacity execution failed: {error.GetType().Name}; no qualification claimed.");
      if (error is OwnedRuntime.RuntimeCommandException command)
      Console.Error.WriteLine($"Owned command={command.Executable}; exit={command.ExitCode}.");
      if (error is ReadinessFailureException readiness)
      Console.Error.WriteLine($"Owned readiness endpoint={readiness.Endpoint}; status={readiness.Status}; transport={readiness.Transport}; TLS={CapacityTls.LastFailure}.");
      if (error is CapacityHttpException rejected)
      Console.Error.WriteLine($"Owned operation={rejected.Operation}; status={(int?)rejected.StatusCode}; code={rejected.Code}.");
      var trace = new StackTrace(error, true).GetFrames().Where(frame =>
      frame.GetMethod()?.DeclaringType?.Namespace?.StartsWith("Cozy.Social.Capacity", StringComparison.Ordinal) == true)
      .Take(8).Select(frame => new
      {
        method = frame.GetMethod()?.DeclaringType?.FullName + "." + frame.GetMethod()?.Name,
        line = frame.GetFileLineNumber()
      });
      Console.Error.WriteLine(JsonSerializer.Serialize(trace));
      if (configuration is not null)
      await SaveAsync(configuration, "execution-failure.json", new
      {
        qualified = false, errorType = error.GetType().Name, methodTrace = trace,
        command = error is OwnedRuntime.RuntimeCommandException failed ? failed.Executable : null,
        commandExitCode = error is OwnedRuntime.RuntimeCommandException exited ? exited.ExitCode : (int?)null,
        operation = error is CapacityHttpException failedOperation ? failedOperation.Operation : null,
        httpStatus = error is HttpRequestException failedRequest ? (int?)failedRequest.StatusCode : null,
        apiErrorCode = error is CapacityHttpException failedApi ? failedApi.Code : null,
        recordedAt = DateTimeOffset.UtcNow
      }, CancellationToken.None);
      return 2;
    }
  }

  public static bool SmokePassed(CapacityResult result) =>
      result.Smoke && result.Measurement.UnexpectedErrors == 0 &&
      result.Measurement.AcknowledgedMessages > 0 && result.Measurement.MissingAcknowledgedMessages == 0 &&
      result.Measurement.DuplicateLogicalMessages == 0 && result.Measurement.DeliveryTimeouts == 0 &&
      result.Measurement.RecoveryVerified &&
      result.Measurement.ObservedDeliveries == result.Measurement.ExpectedDeliveries &&
      result.FailedGates.All(gate => gate is
        "smoke runs cannot qualify capacity" or "ten-minute warmup" or "one-hour sustained healthy workload" or
        "every minute healthy window checked" or "10000 distinct sustained healthy connections" or
        "actual accepted message rate" or "minimum per-minute accepted message rate" or "complete one-hour message dataset");

  public static bool IsConnectionFailure(Exception error) =>
    error is HttpRequestException or IOException or OperationCanceledException or WebSocketException;

  public static HttpClient Http()
  {
    return new(Handler()) { Timeout = TimeSpan.FromSeconds(30) };
  }

  public static SocketsHttpHandler Handler()
  {
    var handler = new SocketsHttpHandler
    {
      UseProxy = false,
      MaxConnectionsPerServer = 2048, PooledConnectionLifetime = TimeSpan.FromMinutes(10),
      ConnectTimeout = TimeSpan.FromSeconds(10)
    };
    CapacityTls.Configure(handler.SslOptions);
    return handler;
  }

  public static Task SaveAsync(CapacityOptions options, string file, object value, CancellationToken ct) =>
    File.WriteAllTextAsync(Path.Combine(options.OutputDirectory, file), JsonSerializer.Serialize(value, Fixture.Json), ct);

  private static async Task<CapacityResult> ExecuteAsync(CapacityOptions options, CancellationToken ct)
  {
    using var http = Http();
    var tokens = Fixture.Tokens();
    var topology = await OwnedRuntime.LoadAsync(options, ct);
    var fixture = await Fixture.LoadAsync(options, tokens, http, ct);
    var journalPath = Path.Combine(options.OutputDirectory, "saved-acknowledgements.bin");
    using var ledger = new DeliveryLedger(fixture, journalPath);
    var pool = new ApiPool(options.Apis);
    var online = new OnlineTracker(fixture.Participants.Length);
    var reads = new ReadMarkerBudget(options.Scenario == "hot-party" ? 1 : 10);
    var connections = fixture.Participants.Select((participant, index) => new ParticipantConnection(
      options, participant, index, pool, online, reads, tokens, http, ledger)).ToArray();
    var sampler = new ResourceSampler(topology, http);
    var windows = new List<MinuteWindow>();
    var onlineSamples = new List<OnlineSample>();
    try
    {
      var before = await sampler.SampleAsync(ct);
      await SaveAsync(options, "resources-before.json", before, ct);
      using var startup = CancellationTokenSource.CreateLinkedTokenSource(ct);
      startup.CancelAfter(TimeSpan.FromMinutes(5));
      await Parallel.ForEachAsync(connections, new ParallelOptions
      {
        MaxDegreeOfParallelism = 64, CancellationToken = ct
      }, async (connection, _) =>
      {
        try { await connection.StartAsync(startup.Token); }
        catch (Exception error) when (!ct.IsCancellationRequested && IsConnectionFailure(error))
        {
          ledger.Failure();
        }
      });
      Console.WriteLine($"Connected {online.Count} distinct owned participants on {topology.Nodes.Count(n => n.Role == "api")} API replicas.");
      if (online.Count != options.Connections)
      {
        var after = await sampler.SampleAsync(ct);
        await SaveAsync(options, "connection-resource-gate.json", new
        {
          requested = options.Connections, actualDistinctOnline = online.Count,
          unexpectedErrors = ledger.Errors, allRequestedConnectionsAttempted = true,
          qualificationWindowNotStarted = true, resources = after
        }, ct);
        return QualificationReport.Evaluate(options, new(online.Count, 0, TimeSpan.Zero,
          0, 0, 0, ledger.Errors, 0, 0, ledger.Acknowledgement.Snapshot(), ledger.Delivery.Snapshot(),
          true, false, ResourceSamplesComplete: before.Complete && after.Complete,
          MeasuredApiReplicas: topology.Nodes.Count(n => n.Role == "api"), EligibleMembershipVerified: true));
      }
      var warmupStarted = Stopwatch.GetTimestamp();
      await ProduceAsync(options, fixture, tokens, http, pool, ledger, options.Warmup, false, false, ct);
      var warmup = Stopwatch.GetElapsedTime(warmupStarted);
      await DrainAsync(connections, ledger, TimeSpan.FromSeconds(120), ct);
      var warmupErrors = ledger.Errors;
      await SaveAsync(options, "resources-healthy-baseline.json", await sampler.SampleAsync(ct), ct);
      online.ResetMinimum();
      using var monitorLifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
      var started = Stopwatch.GetTimestamp();
      var counters = online.BeginWindows(options.Duration, started);
      ledger.Windows = counters;
      var monitor = MonitorAsync();
      await ProduceAsync(options, fixture, tokens, http, pool, ledger, options.Duration, true, false, ct);
      var elapsed = Stopwatch.GetElapsedTime(started);
      await monitorLifetime.CancelAsync();
      await monitor;
      counters.Finish(Stopwatch.GetTimestamp());
      if (windows.Count == counters.Count - 1 && counters.ElapsedSeconds(Stopwatch.GetTimestamp()) >= options.Duration.TotalSeconds)
        await CaptureWindowAsync(windows.Count, ct);
      await DrainAsync(connections, ledger, TimeSpan.FromSeconds(120), ct);
      ledger.Expire(TimeSpan.Zero);
      ledger.FlushJournal();
      var healthyAck = ledger.Acknowledged;
      var healthyExpected = ledger.Expected;
      var healthyObserved = ledger.Observed;
      var healthyErrors = ledger.Errors;
      var ackLatency = ledger.Acknowledgement.Snapshot();
      var deliveryLatency = ledger.Delivery.Snapshot();
      var minimum = online.Minimum;
      var minimumRate = windows.Count == 0 ? 0 : windows.Min(window => window.AcceptedPerSecond);
      var windowDuration = windows.Aggregate(TimeSpan.Zero, (total, window) => total + window.Duration);
      var healthyDuration = windows.Count == counters.Count && windows.All(window => window.MinimumOnline >= options.Connections &&
        window.Errors == 0 && window.AcceptedPerSecond >= options.MessagesPerSecond) &&
        minimum >= options.Connections && healthyErrors == 0 && warmupErrors == 0 ? windowDuration : TimeSpan.Zero;
      await SaveAsync(options, "minute-windows.json", windows, ct);
      await SaveAsync(options, "online-samples.json", onlineSamples, ct);
      Console.WriteLine($"Healthy window finished: saved={healthyAck}; all-recipient-apply={healthyObserved}/{healthyExpected}; errors={healthyErrors}.");
      var recovery = await FaultWorkload.RunAsync(options, fixture, tokens, http, pool, ledger, connections, topology, ct);
      ledger.FlushJournal();
      var audit = await DurabilityAudit.VerifyAsync(journalPath, ct);
      await SaveAsync(options, "durability-audit.json", audit, ct);
      var measurement = new CapacityMeasurement(minimum, healthyAck / elapsed.TotalSeconds, healthyDuration,
        healthyAck, healthyExpected, healthyObserved, healthyErrors, audit.MissingOrChanged,
        audit.LogicalDuplicates + audit.SequenceGaps, ackLatency, deliveryLatency, true,
        recovery.Verified && audit.Complete && ledger.AllAcknowledgedApplied,
        warmup, windows.Count(window => window.Duration >= TimeSpan.FromSeconds(59)),
        minimumRate, await Fixture.VerifyMembershipAsync(fixture, options, ct),
        before.Complete && windows.Count > 0 && windows.All(window => window.Resources.Complete),
        topology.Nodes.Count(node => node.Role == "api"), ledger.MissingDeliveries);
      return QualificationReport.Evaluate(options, measurement);

      async Task MonitorAsync()
      {
        try
        {
          while (!monitorLifetime.IsCancellationRequested)
          {
            var now = Stopwatch.GetTimestamp();
            onlineSamples.Add(new(DateTimeOffset.UtcNow, online.Count, ledger.Acknowledged, ledger.Errors));
            if (windows.Count < counters.Count &&
                counters.ElapsedSeconds(now) >= (windows.Count + 1) * 60)
            {
              await CaptureWindowAsync(windows.Count, monitorLifetime.Token);
              await SaveAsync(options, "minute-windows.json", windows, monitorLifetime.Token);
            }
            ledger.Expire(TimeSpan.FromSeconds(120));
            await Task.Delay(TimeSpan.FromSeconds(1), monitorLifetime.Token);
          }
        }
        catch (OperationCanceledException) when (monitorLifetime.IsCancellationRequested) { }
      }

      async Task CaptureWindowAsync(int index, CancellationToken token)
      {
        counters.Finish(Stopwatch.GetTimestamp());
        var count = counters.Snapshot(index);
        var duration = counters.Duration(index);
        var resources = await sampler.SampleAsync(token);
        if (counters.ElapsedSeconds(Stopwatch.GetTimestamp()) -
            Math.Min(options.Duration.TotalSeconds, (index + 1) * 60) > 15)
          resources = resources with { Complete = false };
        windows.Add(new(DateTimeOffset.UtcNow, duration, count.MinimumOnline,
          count.Accepted / duration.TotalSeconds, count.Errors, reads.Total,
          ledger.ActiveEntries, ledger.MissingDeliveries, resources));
      }
    }
    finally
    {
      await Parallel.ForEachAsync(connections, new ParallelOptions { MaxDegreeOfParallelism = 64 },
        async (connection, _) => await connection.DisposeAsync());
    }
  }

  public static Participant[] Senders(CapacityOptions options, CapacityFixture fixture) =>
    options.Scenario == "hot-party" ? fixture.Participants.Take(Math.Min(10, fixture.Participants.Length)).ToArray() :
    fixture.Participants.GroupBy(participant => participant.ConversationId).Select(group => group.First()).ToArray();

  public static async Task<bool> WaitForSendSlotAsync(SemaphoreSlim gate, long startedAt,
    TimeSpan duration, CancellationToken ct)
  {
    ct.ThrowIfCancellationRequested();
    var remaining = duration - Stopwatch.GetElapsedTime(startedAt);
    if (remaining <= TimeSpan.Zero || !await gate.WaitAsync(remaining, ct)) return false;
    if (Stopwatch.GetElapsedTime(startedAt) < duration) return true;
    gate.Release();
    return false;
  }

  public static async Task ProduceAsync(CapacityOptions options, CapacityFixture fixture, TokenService tokens,
    HttpClient http, ApiPool pool, DeliveryLedger ledger, TimeSpan duration, bool measured, bool recovering, CancellationToken ct)
  {
    if (duration == TimeSpan.Zero) return;
    var senders = Senders(options, fixture);
    using var sendGate = new SemaphoreSlim(256);
    var pending = new HashSet<Task>();
    var started = Stopwatch.GetTimestamp();
    long ordinal = 0;
    // A disclosed 2% offered-rate margin keeps each measured minute above the approved accepted-rate floor.
    var offeredRate = options.MessagesPerSecond * 1.02;
    var planned = (long)Math.Ceiling(duration.TotalSeconds * offeredRate);
    while (ordinal < planned)
    {
      ct.ThrowIfCancellationRequested();
      var due = TimeSpan.FromSeconds(ordinal / offeredRate);
      var wait = due - Stopwatch.GetElapsedTime(started);
      if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
      if (!await WaitForSendSlotAsync(sendGate, started, duration, ct)) break;
      var participant = senders[(int)(ordinal % senders.Length)];
      var api = pool.Select(ordinal);
      var nonce = Guid.NewGuid();
      ledger.Begin(nonce, participant.ConversationId, Stopwatch.GetTimestamp(), participant.UserId,
        measured, PayloadDigest.Hash(Text, null));
      pending.Add(SendAsync(participant, api, nonce));
      pending.RemoveWhere(task => task.IsCompleted);
      ordinal++;
    }
    var tail = duration - Stopwatch.GetElapsedTime(started);
    if (tail > TimeSpan.Zero) await Task.Delay(tail, ct);
    await Task.WhenAll(pending);

    async Task SendAsync(Participant participant, Uri api, Guid nonce)
    {
      try
      {
        MessageDto? saved = null;
        for (var attempt = 0; attempt < (recovering ? 4 : 1); attempt++)
        {
          try
          {
            saved = await Fixture.CallAsync<MessageDto>(http, tokens, participant.UserId, HttpMethod.Post,
              new(pool.Select(attempt, api), $"api/v1/chat/conversations/{participant.ConversationId}/messages"),
              new { conversationId = participant.ConversationId, clientMessageId = nonce, text = Text }, ct);
            break;
          }
          catch (Exception error) when (recovering && !ct.IsCancellationRequested &&
            error is HttpRequestException or OperationCanceledException)
          {
            api = pool.Select(attempt + 1);
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
          }
        }
        if (saved is null) throw new HttpRequestException("Recovery retry did not obtain a saved acknowledgement.");
        ledger.Acknowledge(saved);
      }
      catch (Exception error) when (!ct.IsCancellationRequested &&
        error is HttpRequestException or IOException or OperationCanceledException)
      {
        ledger.Failure();
        ledger.Abandon(nonce);
      }
      finally { sendGate.Release(); }
    }
  }

  public static async Task DrainAsync(ParticipantConnection[] connections, DeliveryLedger ledger, TimeSpan timeout, CancellationToken ct)
  {
    var started = Stopwatch.GetTimestamp();
    foreach (var connection in connections) connection.Wake();
    while (!ledger.AllAcknowledgedApplied && Stopwatch.GetElapsedTime(started) < timeout)
      await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
    if (!ledger.AllAcknowledgedApplied) ledger.Expire(TimeSpan.Zero);
  }

  public sealed record OnlineSample(DateTimeOffset At, int DistinctOnline, long Acknowledged, long Errors);
  public sealed record MinuteWindow(DateTimeOffset At, TimeSpan Duration, int MinimumOnline,
    double AcceptedPerSecond, long Errors, long ReadWrites, int PendingDeliveryMessages, long DeliveryTimeouts, ResourceSample Resources);
}
