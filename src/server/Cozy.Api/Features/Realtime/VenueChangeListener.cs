namespace Cozy.Api.Features.Realtime;

using Microsoft.AspNetCore.SignalR;
using Cozy.Contracts.Features.Venues;
using Npgsql;

public sealed class VenueChangeListener(
  IConfiguration configuration, IHubContext<VenueHub> hub, ILogger<VenueChangeListener> logger) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    var settings = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("Cozy"))
    {
      Pooling = false,
      KeepAlive = 30,
    };

    while (!stoppingToken.IsCancellationRequested)
    {
      try
      {
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        var venues = new HashSet<Guid>();
        var directoryChanged = false;
        connection.Notification += (_, notification) =>
        {
          if (Guid.TryParse(notification.Payload, out var venueId))
          {
            venues.Add(venueId);
          }
          else
          {
            directoryChanged = true;
          }
        };
        await connection.OpenAsync(stoppingToken);
        await using var listen = new NpgsqlCommand("LISTEN cozy_venue_changes", connection);
        await listen.ExecuteNonQueryAsync(stoppingToken);
        // A listener that was offline may have missed a committed change.
        await hub.Clients.All.SendAsync(VenueUpdateEvents.Resync, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
          await connection.WaitAsync(stoppingToken);
          if (directoryChanged)
          {
            await hub.Clients.All.SendAsync(VenueUpdateEvents.Resync, stoppingToken);
          }
          else
          {
            foreach (var venueId in venues)
            {
              await hub.Clients.Group(venueId.ToString("D")).SendAsync(VenueUpdateEvents.VenueChanged, venueId, stoppingToken);
            }
          }

          venues.Clear();
          directoryChanged = false;
        }
      }
      catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
      {
        logger.LogWarning(exception, "Venue change listener disconnected. Reconnecting.");
        await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
      }
    }
  }
}
