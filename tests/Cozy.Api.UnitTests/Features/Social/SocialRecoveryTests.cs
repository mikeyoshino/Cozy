namespace Cozy.Api.UnitTests.Features.Social;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cozy.Api.Features.Identity;
using Cozy.Application.Abstractions;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.ReplaySocialWork;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Feed;
using Cozy.Domain.Features.Identity;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ChatTestFixture;

public sealed class SocialRecoveryTests
{
  [Fact]
  public async Task Replay_resets_only_one_hundred_terminal_rows_per_queue_and_preserves_delivery_metadata()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    var now = f.Database.Clock.Now;
    const string traceParent = "00-11111111111111111111111111111111-2222222222222222-01";
    await using (var db = f.Database.Open())
    {
      var passwordHash = f.Database.Hasher.Hash("long password");
      for (var i = 1; i <= 101; i++)
      {
        db.Add(ChatOutbox.ReceiptsChanged(room.Id, f.A.Id, i, now.AddSeconds(i), traceParent));
        var user = User.RegisterEmail($"recovery-{i}@example.com", passwordHash, "Recovery fixture");
        db.Add(user);
        db.Add(new SocialPushJob
        {
          ConversationId = room.Id, UserId = user.Id, Sequence = 9, LeasedSequence = 3,
          TerminalCode = "retry_exhausted", Attempts = 7, NextAttemptAt = now.AddMinutes(i),
          LeaseId = Guid.NewGuid(), LeaseUntil = now.AddDays(1), LastOutcome = "retry"
        });
      }
      db.Add(ChatOutbox.ReceiptsChanged(room.Id, f.A.Id, 200, now.AddDays(2), traceParent));
      db.Add(ChatOutbox.ReceiptsChanged(room.Id, f.A.Id, 201, now.AddDays(3), traceParent));
      await db.SaveChangesAsync(Ct);
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"""
        UPDATE chat_outbox SET terminal_code = 'retry_exhausted', attempts = 7,
          lease_id = {Guid.NewGuid()}, lease_until = {now.AddDays(1)}, recipient_cursor = {f.B.Id.Value}
        WHERE sequence <= 101 OR sequence = 201
        """, Ct);
      await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE chat_outbox SET published_at = {now} WHERE sequence = 201", Ct);
      await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 2 WHERE id = {f.Stranger.Id.Value}", Ct);
    }
    using var provider = f.Provider(f.Stranger);
    using var scope = provider.CreateScope();
    Success(await Dispatch<OperationReceipt>(scope.ServiceProvider, new ReplaySocialWorkCommand("  controlled recovery  ")));

    await using var verify = f.Database.Open();
    var replayed = await verify.ChatOutbox.AsNoTracking().Where(x => x.Sequence <= 101 && x.TerminalCode == null).ToArrayAsync(Ct);
    Assert.Equal(100, replayed.Length);
    Assert.All(replayed, row =>
    {
      Assert.Equal(0, row.Attempts);
      Assert.Equal(now, row.NextAttemptAt);
      Assert.Null(row.LeaseId);
      Assert.Null(row.LeaseUntil);
      Assert.Null(row.PublishedAt);
      Assert.Equal(f.B.Id, row.RecipientCursor);
      Assert.Equal(traceParent, row.TraceParent);
      Assert.Equal(now.AddSeconds(row.Sequence), row.CreatedAt);
    });
    Assert.Equal(1, await verify.ChatOutbox.CountAsync(x => x.Sequence <= 101 && x.TerminalCode != null && x.Attempts == 7 && x.LeaseId != null, Ct));
    var pending = await verify.ChatOutbox.SingleAsync(x => x.Sequence == 200, Ct);
    Assert.Equal(now.AddDays(2), pending.NextAttemptAt);
    var published = await verify.ChatOutbox.SingleAsync(x => x.Sequence == 201, Ct);
    Assert.Equal("retry_exhausted", published.TerminalCode);
    Assert.Equal(now, published.PublishedAt);
    Assert.Equal(7, published.Attempts);

    var jobs = await verify.Set<SocialPushJob>().AsNoTracking().Where(x => x.TerminalCode == null).ToArrayAsync(Ct);
    Assert.Equal(100, jobs.Length);
    Assert.All(jobs, row =>
    {
      Assert.Equal(0, row.Attempts);
      Assert.Equal(now, row.NextAttemptAt);
      Assert.Null(row.LeaseId);
      Assert.Null(row.LeaseUntil);
      Assert.Equal(9L, row.Sequence);
      Assert.Equal(3L, row.LeasedSequence);
      Assert.Equal("retry", row.LastOutcome);
    });
    Assert.Equal(1, await verify.Set<SocialPushJob>().CountAsync(x => x.TerminalCode != null && x.Attempts == 7 && x.LeaseId != null, Ct));
    var audit = await verify.Set<ModerationAudit>().SingleAsync(Ct);
    Assert.Equal(f.Stranger.Id.Value, audit.ActorId);
    Assert.NotEqual(Guid.Empty, audit.TargetId);
    Assert.Equal("SocialRecovery", audit.Permission);
    Assert.Equal("Terminal", audit.Before);
    Assert.Equal("PendingBoundedReplay", audit.After);
    Assert.Equal("controlled recovery", audit.Reason);
  }

  [Fact]
  public async Task Audit_failure_rolls_back_both_queue_resets()
  {
    await using var f = await ChatTestFixture.CreateAsync(new FailAuditWrite());
    var room = Success(await f.Start(f.A, f.B));
    var nextAttempt = f.Database.Clock.Now.AddDays(1);
    await using (var db = f.Database.Open())
    {
      db.Add(ChatOutbox.ReceiptsChanged(room.Id, f.A.Id, 1, nextAttempt, null));
      db.Add(new SocialPushJob
      {
        ConversationId = room.Id, UserId = f.A.Id, Sequence = 1,
        TerminalCode = "retry_exhausted", Attempts = 7, NextAttemptAt = nextAttempt
      });
      await db.SaveChangesAsync(Ct);
      await db.Database.ExecuteSqlRawAsync("UPDATE chat_outbox SET terminal_code = 'retry_exhausted', attempts = 7", Ct);
      await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 2 WHERE id = {f.Stranger.Id.Value}", Ct);
    }
    using var provider = f.Provider(f.Stranger);
    using var scope = provider.CreateScope();
    await Assert.ThrowsAsync<AuditWriteFailure>(() =>
      scope.ServiceProvider.GetRequiredService<ISender>().Send(new ReplaySocialWorkCommand("controlled recovery"), Ct));

    await using var verify = f.Database.Open();
    var outbox = await verify.ChatOutbox.SingleAsync(Ct);
    Assert.Equal("retry_exhausted", outbox.TerminalCode);
    Assert.Equal(7, outbox.Attempts);
    Assert.Equal(nextAttempt, outbox.NextAttemptAt);
    var push = await verify.Set<SocialPushJob>().SingleAsync(Ct);
    Assert.Equal("retry_exhausted", push.TerminalCode);
    Assert.Equal(7, push.Attempts);
    Assert.Equal(nextAttempt, push.NextAttemptAt);
    Assert.Empty(await verify.Set<ModerationAudit>().ToArrayAsync(Ct));
  }

  [Fact]
  public async Task Real_HTTP_recovery_keeps_database_Admin_authorization_before_validation_and_original_error_envelopes()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    using var host = new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("ConnectionStrings:Cozy", f.Database.ConnectionString);
      builder.UseSetting("Jwt:Key", "cozy-recovery-http-test-key-at-least-thirty-two-bytes-long");
      builder.UseSetting("Jwt:Issuer", "cozy-recovery-test");
      builder.UseSetting("Jwt:Audience", "cozy");
      builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(f.Database.Clock));
    });
    using var client = host.CreateClient();
    async Task AssertFailure(string reason, HttpStatusCode status, int code)
    {
      using var response = await client.PostAsJsonAsync(ReplaySocialWorkCommand.RouteTemplate, new { reason }, Ct);
      Assert.Equal(status, response.StatusCode);
      var envelope = (await response.Content.ReadFromJsonAsync<ApiResponse<OperationReceipt>>(Ct))!;
      Assert.Equal(code, envelope.Code);
      Assert.Null(envelope.Errors);
    }
    await AssertFailure("", HttpStatusCode.Unauthorized, 101);
    var tokens = host.Services.GetRequiredService<ITokenService>();
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(f.A));
    await AssertFailure("", HttpStatusCode.Forbidden, 4603);
    await using var db = f.Database.Open();
    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 2 WHERE id = {f.A.Id.Value}", Ct);
    await AssertFailure(" ", HttpStatusCode.BadRequest, 4600);
    await AssertFailure(new string('x', 1001), HttpStatusCode.BadRequest, 4600);
    using var accepted = await client.PostAsJsonAsync(ReplaySocialWorkCommand.RouteTemplate, new { reason = "  controlled recovery  " }, Ct);
    Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    Assert.True((await accepted.Content.ReadFromJsonAsync<ApiResponse<OperationReceipt>>(Ct))!.Data!.Applied);
    Assert.Equal("controlled recovery", (await db.Set<ModerationAudit>().SingleAsync(Ct)).Reason);
    var admin = await db.Users.AsNoTracking().SingleAsync(x => x.Id == f.A.Id, Ct);
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(admin));
    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 0 WHERE id = {f.A.Id.Value}", Ct);
    await AssertFailure("controlled recovery", HttpStatusCode.Forbidden, 4603);
    Assert.Equal(1, await db.Set<ModerationAudit>().CountAsync(Ct));
  }

  private sealed class AuditWriteFailure : Exception;
  private sealed class FailAuditWrite : SaveChangesInterceptor
  {
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
      InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
      if (eventData.Context!.ChangeTracker.Entries<ModerationAudit>().Any(x => x.State == EntityState.Added))
        throw new AuditWriteFailure();
      return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
  }
}
