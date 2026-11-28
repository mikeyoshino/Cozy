namespace Cozy.Infrastructure.Features.Push;

using Cozy.Application.Features.Push;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Persistence;
using Npgsql;
using Cozy.Application.Common.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

public sealed class PostgresSocialPush(CozyDbContext db, IPushProvider provider, TimeProvider clock) : ISocialPush
{
  public async Task QueueAsync(Guid room, long sequence, Guid[] users, CancellationToken ct)
  {
    if (users.Length == 0) return;
    await db.Database.ExecuteSqlRawAsync(
      """
      INSERT INTO social_push_jobs (conversation_id, user_id, sequence, next_attempt_at, attempts)
      SELECT @room, u, @sequence, @when, 0 FROM unnest(@users) u
      WHERE EXISTS (SELECT 1 FROM chat_messages m WHERE m.conversation_id = @room AND m.sequence = @sequence AND m.sender_id <> u)
      ON CONFLICT (conversation_id, user_id) DO UPDATE
        SET sequence = greatest(social_push_jobs.sequence, EXCLUDED.sequence),
          terminal_code = CASE WHEN social_push_jobs.sequence < EXCLUDED.sequence THEN NULL ELSE social_push_jobs.terminal_code END,
          attempts = CASE WHEN social_push_jobs.sequence < EXCLUDED.sequence THEN 0 ELSE social_push_jobs.attempts END
      """, [new NpgsqlParameter("room", room), new NpgsqlParameter("sequence", sequence), new NpgsqlParameter("when", clock.GetUtcNow().AddSeconds(5)),
        new NpgsqlParameter("users", users)], ct);
  }
  public async Task<int> DispatchAsync(CancellationToken ct)
  {
    var now = clock.GetUtcNow();
    var lease = Guid.NewGuid();
    var jobs = await db.ExecuteInTransactionAsync(async () =>
    {
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"""
        WITH claim AS (SELECT conversation_id, user_id FROM social_push_jobs WHERE terminal_code IS NULL AND next_attempt_at <= {now}
          AND (lease_until IS NULL OR lease_until <= {now})
          AND pg_try_advisory_xact_lock(hashtextextended('push-job:' || conversation_id::text || ':' || user_id::text, 20261127))
          ORDER BY next_attempt_at FOR UPDATE SKIP LOCKED LIMIT 16)
        UPDATE social_push_jobs j SET lease_id = {lease}, lease_until = {now.AddMinutes(2)}, leased_sequence = sequence, attempts = attempts + 1
        FROM claim c WHERE j.conversation_id = c.conversation_id AND j.user_id = c.user_id
        """, ct);
      return await db.Set<SocialPushJob>().AsNoTracking().Where(x => x.LeaseId == lease).ToArrayAsync(ct);
    }, ct);
    foreach (var job in jobs)
    {
      if (!await RenewAsync(db, job, ct)) continue;
      var trace = await db.ChatOutbox.AsNoTracking().Where(x => x.ConversationId == job.ConversationId &&
        x.Sequence == job.LeasedSequence && x.Kind == ChatOutboxKind.MessageSaved).Select(x => x.TraceParent).SingleOrDefaultAsync(ct);
      using var consumer = MediaTraceContext.StartMessage("social_push", System.Diagnostics.ActivityKind.Consumer, MediaTraceContext.Parse(trace));
      using var observation = CozyDiagnostics.StartSocial(CozyDiagnostics.SocialOperation.Push, ct);
      var permitted = await Eligible(job, ct);
      var devices = permitted ? await db.Set<SocialPushDevice>().AsNoTracking().Where(x => x.UserId == job.UserId && x.PermissionGranted).Take(20).ToArrayAsync(ct) : [];
      var outcome = PushOutcome.Suppressed;
      var generation = await db.ConversationMembers.AsNoTracking().Where(x => x.ConversationId == job.ConversationId &&
        x.UserId == job.UserId).Select(x => (long?)x.Generation).SingleOrDefaultAsync(ct);
      using var heartbeatCancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
      var heartbeat = HeartbeatAsync(job, heartbeatCancellation.Token);
      try
      {
      foreach (var device in devices)
      {
        if (!await RenewAsync(db, job, ct)) break;
        PushOutcome result;
        try
        {
          using var prepared = await provider.PrepareAsync(new(device.InstallationId, device.Revision, device.Platform, device.Token), ct);
          var submission = await AdmitAsync(job, device, generation, prepared, ct);
          if (submission is null) continue;
          result = await submission;
        }
        catch (PushProviderException failure) { result = failure.Outcome; }
        catch (HttpRequestException) { result = PushOutcome.Retry; }
        catch (IOException) { result = PushOutcome.Retry; }
        catch (UnauthorizedAccessException) { result = PushOutcome.Retry; }
        catch (TimeoutException) { result = PushOutcome.Retry; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { result = PushOutcome.Retry; }
        catch (CryptographicException) { result = PushOutcome.Terminal; }
        catch (JsonException) { result = PushOutcome.Terminal; }
        catch (NpgsqlException) { result = PushOutcome.Retry; }
        outcome = Combine(outcome, result);
        if (result == PushOutcome.Expired)
          await db.Set<SocialPushDevice>().Where(x => x.InstallationId == device.InstallationId && x.Revision == device.Revision &&
            x.UserId == job.UserId && x.TokenHash == device.TokenHash).ExecuteUpdateAsync(x => x.SetProperty(d => d.PermissionGranted, false), ct);
      }
      }
      finally
      {
        await heartbeatCancellation.CancelAsync();
        await heartbeat;
      }
      if (!await RenewAsync(db, job, ct)) continue;
      var retry = outcome is PushOutcome.Retry or PushOutcome.Unconfigured;
      var next = clock.GetUtcNow().AddSeconds(outcome == PushOutcome.Unconfigured ? 300 : Math.Min(300, Math.Pow(2, Math.Min(job.Attempts, 8))));
      var terminal = outcome == PushOutcome.Terminal || (retry && job.Attempts >= 20 && outcome != PushOutcome.Unconfigured) ? "push_retry_exhausted" : null;
      if (!retry && terminal is null)
        await db.Set<SocialPushJob>().Where(x => x.ConversationId == job.ConversationId && x.UserId == job.UserId && x.LeaseId == lease &&
          x.Sequence == job.LeasedSequence).ExecuteDeleteAsync(ct);
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE social_push_jobs SET lease_id = NULL, lease_until = NULL, next_attempt_at = {next}, last_outcome = {outcome.ToString()}, terminal_code = CASE WHEN sequence > leased_sequence THEN NULL ELSE {terminal} END WHERE conversation_id = {job.ConversationId} AND user_id = {job.UserId.Value} AND lease_id = {lease}", ct);
      observation.Outcome = outcome.ToString().ToLowerInvariant();
    }
    return jobs.Length;
  }

    private static PushOutcome Combine(PushOutcome previous, PushOutcome next)
    {
      static int Priority(PushOutcome value) => value switch
      {
        PushOutcome.Retry => 6, PushOutcome.Unconfigured => 5, PushOutcome.Terminal => 4,
        PushOutcome.Accepted => 3, PushOutcome.Expired => 2, _ => 1
      };
      return Priority(next) > Priority(previous) ? next : previous;
    }

    private async Task<bool> RenewAsync(CozyDbContext context, SocialPushJob job, CancellationToken ct)
    {
      var now = clock.GetUtcNow();
      return await context.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE social_push_jobs SET lease_until = {now.AddMinutes(2)} WHERE conversation_id = {job.ConversationId} AND user_id = {job.UserId.Value} AND lease_id = {job.LeaseId} AND lease_until > {now}", ct) == 1;
    }

    private async Task HeartbeatAsync(SocialPushJob job, CancellationToken ct)
    {
      using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30), clock);
      await using var heartbeatDb = new CozyDbContext(new DbContextOptionsBuilder<CozyDbContext>()
        .UseNpgsql(db.Database.GetConnectionString()).Options);
      try
      {
        while (await timer.WaitForNextTickAsync(ct))
          if (!await RenewAsync(heartbeatDb, job, ct)) return;
      }
      catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private async Task<Task<PushOutcome>?> AdmitAsync(SocialPushJob job, SocialPushDevice device, long? generation,
      PreparedPushSubmission prepared, CancellationToken ct)
    {
      var sender = await db.ChatMessages.AsNoTracking().Where(x => x.ConversationId == job.ConversationId &&
        x.Sequence == job.LeasedSequence).Select(x => (UserId?)x.SenderId).SingleOrDefaultAsync(ct);
      if (sender is null) return null;
      var resources = new[] { sender.Value.Value, job.UserId.Value }.Distinct().OrderBy(x => x.ToString("N"), StringComparer.Ordinal)
        .Select(x => $"profile:{x:N}").Concat([
          $"conversation:{job.ConversationId:N}", $"push-device:{device.InstallationId:N}",
          $"push-job:{job.ConversationId:D}:{job.UserId.Value:D}"]).ToArray();
      var locked = new List<string>();
      if (db.GetService<IDbContextOptions>() is not DbContextOptions<CozyDbContext> configured)
        throw new InvalidOperationException("Push admission requires the configured persistence context.");
      // Session locks disappear on reconnect, so their authorization checks must fail closed.
      var admissionOptions = new DbContextOptionsBuilder<CozyDbContext>(configured)
        .UseNpgsql(db.Database.GetConnectionString(), options =>
          options.ExecutionStrategy(dependencies => new NonRetryingExecutionStrategy(dependencies))).Options;
      await using var admission = new CozyDbContext(admissionOptions);
      await admission.Database.OpenConnectionAsync(ct);
      try
      {
        foreach (var resource in resources)
        {
          await admission.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_lock(hashtextextended({resource}, 20261127))", ct);
          locked.Add(resource);
        }
        if (!await Eligible(admission, job, ct) ||
            !await admission.ConversationMembers.AsNoTracking().AnyAsync(x => x.ConversationId == job.ConversationId &&
              x.UserId == job.UserId && x.Active && x.Generation == generation, ct) ||
            !await admission.Set<SocialPushDevice>().AsNoTracking().AnyAsync(x => x.InstallationId == device.InstallationId &&
              x.Revision == device.Revision && x.UserId == job.UserId && x.TokenHash == device.TokenHash && x.PermissionGranted, ct) ||
            !await RenewAsync(admission, job, ct))
          return null;
        // This invocation is the submission linearization point. Revocations committed before it suppress;
        // already-submitted generic notifications cannot be recalled from APNs/FCM. No transaction spans HTTP.
        return prepared.SubmitAsync(ct);
      }
      finally
      {
        try
        {
          if (admission.Database.GetDbConnection().State == System.Data.ConnectionState.Open)
            foreach (var resource in locked.AsEnumerable().Reverse())
              await admission.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_unlock(hashtextextended({resource}, 20261127))", CancellationToken.None);
        }
        finally { await admission.Database.CloseConnectionAsync(); }
      }
    }

  private Task<bool> Eligible(SocialPushJob job, CancellationToken ct) => Eligible(db, job, ct);
  private static Task<bool> Eligible(CozyDbContext context, SocialPushJob job, CancellationToken ct) => context.ConversationMembers.AsNoTracking().AnyAsync(m =>
    m.ConversationId == job.ConversationId && m.UserId == job.UserId && m.Active && m.JoinedAtSequence < job.LeasedSequence &&
    m.ReadSequence < job.LeasedSequence && context.ChatMessages.Any(msg => msg.ConversationId == job.ConversationId && msg.Sequence == job.LeasedSequence &&
      msg.SenderId != job.UserId && !msg.Hidden && !context.UserBlocks.Any(b => (b.BlockerId == job.UserId && b.BlockedId == msg.SenderId) ||
        (b.BlockerId == msg.SenderId && b.BlockedId == job.UserId))), ct);
}
