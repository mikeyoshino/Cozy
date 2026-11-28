namespace Cozy.Api.Features.Chat;

using Cozy.Application.Common.Diagnostics;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Persistence;
using Cozy.Observability;
using Microsoft.EntityFrameworkCore;

public sealed class SocialOperationsWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<SocialOperationsWorker> logger) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken ct)
  {
    while (!ct.IsCancellationRequested)
    {
      try
      {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CozyDbContext>();
        var pending = db.ChatOutbox.AsNoTracking().Where(x => x.PublishedAt == null && x.TerminalCode == null);
        var oldest = await pending.MinAsync(x => (DateTimeOffset?)x.CreatedAt, ct);
        CozyDiagnostics.RecordSocialBacklog("outbox", await pending.LongCountAsync(x => x.Kind != ChatOutboxKind.ReceiptsChanged, ct),
          oldest is null ? 0 : (clock.GetUtcNow() - oldest.Value).TotalSeconds);
        CozyDiagnostics.RecordSocialBacklog("receipts", await pending.LongCountAsync(x => x.Kind == ChatOutboxKind.ReceiptsChanged, ct));
        CozyDiagnostics.RecordSocialBacklog("push", await db.Set<SocialPushJob>().LongCountAsync(x => x.TerminalCode == null, ct));
        CozyDiagnostics.RecordSocialBacklog("terminal", await db.ChatOutbox.LongCountAsync(x => x.TerminalCode != null, ct) +
          await db.Set<SocialPushJob>().LongCountAsync(x => x.TerminalCode != null, ct));
      }
      catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
      catch (Exception exception) { ExceptionTelemetry.Record(logger, exception, "social_operations"); }
      await Task.Delay(TimeSpan.FromSeconds(30), ct);
    }
  }
}
