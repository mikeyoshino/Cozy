namespace Cozy.Api.Features.Bookings;

using Cozy.Application.Common.Diagnostics;
using Cozy.Infrastructure.Features.Promotions;
using Cozy.Observability;

public sealed class BookingExpiryWorker(IServiceScopeFactory scopes, ILogger<BookingExpiryWorker> logger) : BackgroundService
{
  private const string Job = "booking_expiry";

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
    while (await timer.WaitForNextTickAsync(stoppingToken))
    {
      using var job = CozyDiagnostics.StartWorker(Job);
      try
      {
        await using var scope = scopes.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CommerceService>();
        await service.ExpirePending(stoppingToken);
        await service.DeliverPendingNotifications(null, stoppingToken);
      }
      catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
      {
        job.Outcome = CozyDiagnostics.Cancelled;
        break;
      }
      catch (Exception exception)
      {
        job.Outcome = CozyDiagnostics.Error;
        if (!stoppingToken.IsCancellationRequested)
        {
          CozyDiagnostics.WorkerRetry(Job, job.Outcome);
        }
        ExceptionTelemetry.Record(logger, exception, Job);
      }
    }
  }
}
