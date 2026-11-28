namespace Cozy.Api.Features.Chat;

using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Chat;
using Cozy.Contracts.Features.Chat;
using Cozy.Observability;

public sealed class SocialOutboxWorker(IServiceScopeFactory scopes, ISocialNotifier notifier, ILogger<SocialOutboxWorker> logger) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    await Task.WhenAll(Run(false, stoppingToken), Run(true, stoppingToken));
  }

  private async Task Run(bool receipts, CancellationToken ct)
  {
    while (!ct.IsCancellationRequested)
    {
      try
      {
        using var scope = scopes.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<ISocialOutbox>();
        var work = await outbox.ClaimAsync(receipts, ct);
        foreach (var dispatch in work)
        {
          using var span = MediaTraceContext.StartMessage("social_fanout", System.Diagnostics.ActivityKind.Consumer, MediaTraceContext.Parse(dispatch.TraceParent));
          using var observation = CozyDiagnostics.StartWorker(receipts ? "social_receipts" : "social_outbox");
          using var socialObservation = CozyDiagnostics.StartSocial(receipts ? CozyDiagnostics.SocialOperation.ReceiptsFanout : CozyDiagnostics.SocialOperation.Fanout, ct);
          try
          {
            var after = dispatch.RecipientCursor;
            while (!ct.IsCancellationRequested)
            {
              var users = await outbox.RecipientsAsync(dispatch, after, 256, ct);
              if (users.Length == 0) break;
              // Network fanout never holds a database transaction or room write lock.
              await notifier.NotifyAsync(users, new SocialInvalidation(dispatch.RoomId, dispatch.Sequence, dispatch.Version, dispatch.Kind.ToString()), ct);
              if (dispatch.Kind == Cozy.Domain.Features.Chat.ChatOutboxKind.MessageSaved)
                await scope.ServiceProvider.GetRequiredService<Cozy.Application.Features.Push.ISocialPush>().QueueAsync(dispatch.RoomId, dispatch.Sequence, users, ct);
              after = users[^1];
              if (!await outbox.CheckpointAsync(dispatch, after.Value, ct)) break;
            }
            await outbox.CompleteAsync(dispatch, ct);
            socialObservation.Outcome = CozyDiagnostics.Success;
          }
          catch (OperationCanceledException) when (ct.IsCancellationRequested) { observation.Outcome = socialObservation.Outcome = CozyDiagnostics.Cancelled; throw; }
          catch (Exception exception)
          {
            observation.Outcome = CozyDiagnostics.Error;
            ExceptionTelemetry.Record(logger, exception, receipts ? "social_receipts" : "social_outbox");
            await outbox.FailAsync(dispatch, ct);
          }
        }
        await Task.Delay(work.Length == 0 ? 500 : 25, ct);
      }
      catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
      catch (Exception exception)
      {
        ExceptionTelemetry.Record(logger, exception, receipts ? "social_receipt_claim" : "social_outbox_claim");
        await Task.Delay(TimeSpan.FromSeconds(5), ct);
      }
    }
  }
}
