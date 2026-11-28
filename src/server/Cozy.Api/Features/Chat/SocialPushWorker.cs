namespace Cozy.Api.Features.Chat;

using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Push;
using Cozy.Observability;

public sealed class SocialPushWorker(IServiceScopeFactory scopes, ILogger<SocialPushWorker> logger) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken ct)
  {
    while (!ct.IsCancellationRequested)
    {
      try
      {
        using var scope = scopes.CreateScope();
        using var observation = CozyDiagnostics.StartWorker("social_push");
        var count = await scope.ServiceProvider.GetRequiredService<ISocialPush>().DispatchAsync(ct);
        await Task.Delay(count == 0 ? 1000 : 25, ct);
      }
      catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
      catch (Exception exception)
      {
        ExceptionTelemetry.Record(logger, exception, "social_push");
        await Task.Delay(TimeSpan.FromSeconds(5), ct);
      }
    }
  }
}
