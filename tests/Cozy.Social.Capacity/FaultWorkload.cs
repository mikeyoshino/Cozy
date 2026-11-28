namespace Cozy.Social.Capacity;

using System.Diagnostics;
using System.Net;
using System.Collections.Concurrent;
using Cozy.Api.Identity;
using Cozy.Contracts.Features.Chat;

public sealed record FaultResult(bool ApiNodeLoss, bool RedisInterruption, bool ReplayMatched,
  bool ExplicitOverloadRejection, bool AllAcknowledgedApplied, int OverloadAccepted, int OverloadRejected,
  int RejectedButPersisted, bool Verified, long ApiLossSavedMessages, long RedisLossSavedMessages,
  long FaultErrors, bool AllLogicalParticipantsReconnected, long ExpectedRecipientApplies, long ActualRecipientApplies,
  int OverloadAttempts, int OverloadConcurrency, double OverloadElapsedSeconds,
  int OverloadTimeouts, int OverloadOtherFailures, int UnknownOutcomePersisted);

public static class FaultWorkload
{
  public static async Task<FaultResult> RunAsync(CapacityOptions options, CapacityFixture fixture, TokenService tokens,
    HttpClient http, ApiPool pool, DeliveryLedger ledger, ParticipantConnection[] connections,
    RuntimeTopology topology, CancellationToken ct)
  {
    var apiNode = topology.Nodes.First(node => node.Role == "api");
    var unavailable = new Uri(apiNode.Url);
    var apiLoss = false;
    var redisInterrupted = false;
    var beforeErrors = ledger.Errors;
    var beforeSaved = ledger.TotalAcknowledged;
    long apiLossSaved = 0;
    ledger.FlushJournal();
    var beforeAudit = await DurabilityAudit.VerifyAsync(Path.Combine(options.OutputDirectory, "saved-acknowledgements.bin"), ct);
    await Program.SaveAsync(options, "durability-before-faults.json", beforeAudit, ct);
    await OwnedRuntime.StopNodeAsync(apiNode, topology.ExecutionId, ct);
    apiLoss = true;
    pool.MarkDown(unavailable);
    OwnedNode? replacement = null;
    try
    {
      await Program.ProduceAsync(options, fixture, tokens, http, pool, ledger, TimeSpan.FromSeconds(10), false, true, ct);
      apiLossSaved = ledger.TotalAcknowledged - beforeSaved;
      await Parallel.ForEachAsync(connections, new ParallelOptions
      {
        MaxDegreeOfParallelism = 64, CancellationToken = ct
      }, async (connection, token) => await connection.FailoverAsync(unavailable, token));
      await Program.DrainAsync(connections, ledger, TimeSpan.FromSeconds(120), ct);
    }
    finally
    {
      replacement = await OwnedRuntime.StartNodeAsync("api", apiNode.DotnetPath, apiNode.AssemblyPath,
        apiNode.Url, apiNode.WorkingDirectory, topology.ExecutionId, CancellationToken.None);
      var updated = topology with
      {
        Nodes = topology.Nodes.Select(node => node.ProcessId == apiNode.ProcessId ? replacement : node).ToArray()
      };
      await File.WriteAllTextAsync(options.TopologyFile,
        System.Text.Json.JsonSerializer.Serialize(updated, Fixture.Json), CancellationToken.None);
      pool.MarkUp(unavailable);
    }
    await WaitReadyAsync(http, unavailable, ct);
    var label = await OwnedRuntime.CommandAsync("docker", ["inspect", "--format",
      "{{index .Config.Labels \"cozy.social.capacity.execution\"}}", topology.RedisContainer], ct);
    if (label.Trim() != topology.ExecutionId.ToString("N"))
      throw new InvalidOperationException("Redis fault ownership changed.");
    await OwnedRuntime.CommandAsync("docker", ["pause", topology.RedisContainer], ct);
    var beforeRedis = ledger.TotalAcknowledged;
    try
    {
      redisInterrupted = true;
      await Program.ProduceAsync(options, fixture, tokens, http, pool, ledger, TimeSpan.FromSeconds(10), false, true, ct);
    }
    finally
    {
      await OwnedRuntime.CommandAsync("docker", ["unpause", topology.RedisContainer], CancellationToken.None);
    }
    var redisLossSaved = ledger.TotalAcknowledged - beforeRedis;
    await Program.DrainAsync(connections, ledger, TimeSpan.FromSeconds(120), ct);
    var actor = Program.Senders(options, fixture)[^1];
    var nonce = Guid.NewGuid();
    var body = new { conversationId = actor.ConversationId, clientMessageId = nonce, text = "owned replay recovery probe" };
    ledger.Begin(nonce, actor.ConversationId, Stopwatch.GetTimestamp(), actor.UserId, measured: false,
      PayloadDigest.Hash(body.text, null));
    var saved = await Fixture.CallAsync<MessageDto>(http, tokens, actor.UserId, HttpMethod.Post,
      new(pool.Select(0), $"api/v1/chat/conversations/{actor.ConversationId}/messages"), body, ct);
    ledger.Acknowledge(saved);
    var replay = await Fixture.CallAsync<MessageDto>(http, tokens, actor.UserId, HttpMethod.Post,
      new(pool.Select(1), $"api/v1/chat/conversations/{actor.ConversationId}/messages"), body, ct);
    var replayMatched = saved == replay;
    var rejected = new ConcurrentBag<Guid>();
    var unknown = new ConcurrentBag<Guid>();
    var accepted = 0;
    var otherFailures = 0;
    const int overloadAttempts = 256;
    const int overloadConcurrency = 16;
    var overloadStarted = Stopwatch.GetTimestamp();
    await Parallel.ForEachAsync(Enumerable.Range(0, overloadAttempts), new ParallelOptions
    {
      MaxDegreeOfParallelism = overloadConcurrency, CancellationToken = ct
    }, async (index, cancellation) =>
    {
      var probe = Guid.NewGuid();
      ledger.Begin(probe, actor.ConversationId, Stopwatch.GetTimestamp(), actor.UserId, measured: false);
      try
      {
        var acknowledgement = await Fixture.CallAsync<MessageDto>(http, tokens, actor.UserId, HttpMethod.Post,
          new(pool.Select(index), $"api/v1/chat/conversations/{actor.ConversationId}/messages"),
          new { conversationId = actor.ConversationId, clientMessageId = probe, text = "owned explicit overload probe" }, cancellation);
        ledger.Acknowledge(acknowledgement);
        Interlocked.Increment(ref accepted);
      }
      catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.TooManyRequests)
      {
        rejected.Add(probe);
        ledger.Abandon(probe);
      }
      catch (OperationCanceledException) when (!ct.IsCancellationRequested)
      {
        unknown.Add(probe);
        ledger.Abandon(probe);
      }
      catch (HttpRequestException)
      {
        Interlocked.Increment(ref otherFailures);
        ledger.Abandon(probe);
      }
    });
    var overloadElapsed = Stopwatch.GetElapsedTime(overloadStarted);
    await using var db = new Npgsql.NpgsqlConnection(Fixture.OwnedDatabase());
    await db.OpenAsync(ct);
    await using var query = new Npgsql.NpgsqlCommand(
      "SELECT count(*) FROM chat_messages WHERE client_message_id = ANY(@rejected)", db);
    query.Parameters.AddWithValue("rejected", rejected.ToArray());
    var rejectedSaved = Convert.ToInt32(await query.ExecuteScalarAsync(ct));
    await using var unknownQuery = new Npgsql.NpgsqlCommand(
      "SELECT count(*) FROM chat_messages WHERE client_message_id = ANY(@unknown)", db);
    unknownQuery.Parameters.AddWithValue("unknown", unknown.ToArray());
    var unknownSaved = Convert.ToInt32(await unknownQuery.ExecuteScalarAsync(ct));
    await Program.DrainAsync(connections, ledger, TimeSpan.FromSeconds(120), ct);
    var applied = ledger.AllAcknowledgedApplied;
    var online = connections.All(connection => connection.Connected);
    var overload = rejected.Count > 0 && rejectedSaved == 0 && unknown.IsEmpty && otherFailures == 0;
    var result = new FaultResult(apiLoss, redisInterrupted, replayMatched, overload, applied,
      accepted, rejected.Count, rejectedSaved,
      apiLoss && redisInterrupted && apiLossSaved > 0 && redisLossSaved > 0 && replayMatched && overload &&
      applied && online && beforeAudit.Complete, apiLossSaved, redisLossSaved, ledger.Errors - beforeErrors,
      online, ledger.TotalExpected, ledger.TotalObserved, overloadAttempts, overloadConcurrency, overloadElapsed.TotalSeconds,
      unknown.Count, otherFailures, unknownSaved);
    await Program.SaveAsync(options, "recovery.json", result, ct);
    return result;
  }

  public static async Task WaitReadyAsync(HttpClient http, Uri endpoint, CancellationToken ct)
  {
    var started = Stopwatch.GetTimestamp();
    int? status = null;
    var transport = "";
    while (Stopwatch.GetElapsedTime(started) < TimeSpan.FromMinutes(2))
    {
      try
      {
        using var response = await http.GetAsync(new Uri(endpoint, "health/ready"), ct);
        status = (int)response.StatusCode;
        if (response.IsSuccessStatusCode) return;
      }
      catch (HttpRequestException error)
      {
        transport = error.HttpRequestError.ToString();
        if (error.HttpRequestError == HttpRequestError.SecureConnectionError && CapacityTls.LastFailure.Length != 0)
          throw new ReadinessFailureException(endpoint.AbsoluteUri, status, transport);
      }
      await Task.Delay(TimeSpan.FromSeconds(1), ct);
    }
    throw new ReadinessFailureException(endpoint.AbsoluteUri, status, transport);
  }
}

public sealed class ReadinessFailureException(string endpoint, int? status, string transport)
  : InvalidOperationException("Owned API did not become ready.")
{
  public string Endpoint { get; } = endpoint;
  public int? Status { get; } = status;
  public string Transport { get; } = transport;
}
