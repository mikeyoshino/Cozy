namespace Cozy.Api.UnitTests.Features.Social;

using System.Data.Common;
using Cozy.Application.Abstractions;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Feed;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;
using static ChatTestFixture;

public sealed class SocialReportEvidenceTests
{
  [Fact]
  public async Task Evidence_reads_only_claimed_report_target_and_commits_audit_with_the_read_authorization()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    var message = Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "reported evidence"));
    await using var db = f.Database.Open();
    var report = await Report(f, db, room.Id, message.Id);
    var source = Source(db, f);
    Assert.Equal(102, (await Inspect(source, f.B.Id.Value, report.Id)).Error!.Code);
    var evidence = Success(await Inspect(source, f.Stranger.Id.Value, report.Id));
    Assert.Equal(message.Id, evidence.Id);
    Assert.Equal("reported evidence", evidence.Text);
    var audit = await db.Set<ModerationAudit>().AsNoTracking().SingleAsync(Ct);
    Assert.Equal(report.Id, audit.TargetId);
    Assert.Equal("SocialEvidence", audit.Permission);
    Assert.DoesNotContain("reported evidence", audit.Reason);
    Assert.DoesNotContain("reported evidence", audit.Before);
    Assert.DoesNotContain("reported evidence", audit.After);
  }

  [Fact]
  public async Task Failed_evidence_audit_commit_does_not_return_private_evidence_or_persist_a_partial_audit()
  {
    var fault = new AuditCommitFailure();
    await using var f = await ChatTestFixture.CreateAsync(fault);
    var room = Success(await f.Start(f.A, f.B));
    var message = Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "reported evidence"));
    await using var db = f.Database.Open();
    var report = await Report(f, db, room.Id, message.Id);
    var source = Source(db, f);
    fault.Armed = true;
    await Assert.ThrowsAsync<InvalidOperationException>(() => Inspect(source, f.Stranger.Id.Value, report.Id));
    await using var observer = f.Database.Open();
    Assert.Equal(0, await observer.Set<ModerationAudit>().CountAsync(Ct));
  }

  private static async Task<SocialReport> Report(ChatTestFixture f, CozyDbContext db, Guid room, Guid message)
  {
    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 2 WHERE id = {f.Stranger.Id.Value}", Ct);
    var report = SocialReport.Create(f.B.Id, f.A.Id, room, message, "harassment", "Review requested", f.Database.Clock.Now);
    report.Claim(f.Stranger.Id);
    db.Add(report);
    await db.SaveChangesAsync(Ct);
    return report;
  }

  private static object Source(CozyDbContext db, ChatTestFixture f)
  {
    var type = typeof(Cozy.Infrastructure.DependencyInjection).Assembly.GetType("Cozy.Infrastructure.Features.Chat.PostgresSocialEvidence");
    Assert.NotNull(type);
    return Activator.CreateInstance(type, db, new PostgresSocialTransactionLocks(db), new NoFiles(), f.Database.Clock)!;
  }

  private static Task<Result<MessageDto>> Inspect(object source, Guid actor, Guid report) =>
    (Task<Result<MessageDto>>)source.GetType().GetMethod("InspectAsync")!.Invoke(source, [actor, report, Ct])!;

  private sealed class NoFiles : IFileStorage
  {
    public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => Task.FromResult<Stream?>(null);
    public Task SaveAsync(string key, Stream content, long maximumBytes, CancellationToken ct) => throw new NotSupportedException();
    public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    public Task CleanupTemporaryAsync(DateTimeOffset olderThan, CancellationToken ct) => Task.CompletedTask;
  }

  private sealed class AuditCommitFailure : DbTransactionInterceptor
  {
    public bool Armed { get; set; }
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
      TransactionEventData data, InterceptionResult result, CancellationToken ct = default) =>
      Armed ? throw new InvalidOperationException("Injected audit commit failure.") : ValueTask.FromResult(result);
  }
}
