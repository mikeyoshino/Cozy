namespace Cozy.Api.Features.Bookings;

using Cozy.Infrastructure.Features.Promotions;

public sealed class BookingExpiryWorker(IServiceScopeFactory scopes, ILogger<BookingExpiryWorker> logger) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
    while (await timer.WaitForNextTickAsync(stoppingToken))
    {
      try
      {
        await using var scope = scopes.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CommerceService>();
        await service.ExpirePending(stoppingToken);
        await service.DeliverPendingNotifications(null, stoppingToken);
      }
      catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
      {
        logger.LogError(ex, "Booking expiry and notification delivery will retry on the next interval.");
      }
    }
  }
}
