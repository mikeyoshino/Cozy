namespace Cozy.Api.Features.Realtime;

using Microsoft.AspNetCore.SignalR;
using Cozy.Application.Common.Diagnostics;
using Cozy.Contracts.Features.Venues;
using Cozy.Observability;
using Npgsql;

public sealed class VenueChangeListener(
  IConfiguration configuration, IHubContext<VenueHub> hub, ILogger<VenueChangeListener> logger) : BackgroundService
{
  private const string ListenerJob = "venue_listener";

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    while (!stoppingToken.IsCancellationRequested)
    {
      var awaitingNotification = false;
      try
      {
        await using var connection = new NpgsqlConnection();
        var venues = new HashSet<Guid>();
        var directoryChanged = false;
        var malformed = false;
        connection.Notification += (_, notification) =>
        {
          if (Guid.TryParse(notification.Payload, out var venueId))
          {
            venues.Add(venueId);
          }
          else
          {
            directoryChanged = true;
            malformed |= notification.Payload != "directory";
          }
        };
        await Connect(connection, stoppingToken);
        // A listener that was offline may have missed a committed change.
        await Dispatch(venues, directoryChanged: true, malformed: false, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
          awaitingNotification = true;
          await connection.WaitAsync(stoppingToken);
          awaitingNotification = false;
          if (directoryChanged || venues.Count != 0)
          {
            await Dispatch(venues, directoryChanged, malformed, stoppingToken);
          }

          venues.Clear();
          directoryChanged = false;
          malformed = false;
        }
      }
      catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
      {
        break;
      }
      catch (Exception exception)
      {
        if (awaitingNotification)
        {
          CozyDiagnostics.WorkerFailure(ListenerJob, CozyDiagnostics.Error);
        }
        using (CozyDiagnostics.StartOperation("venue_listener.retry"))
        {
          ExceptionTelemetry.Record(logger, exception, ListenerJob, LogLevel.Warning);
        }
        if (stoppingToken.IsCancellationRequested)
        {
          break;
        }
        CozyDiagnostics.WorkerRetry(ListenerJob, CozyDiagnostics.Error);
        await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
      }
    }
  }

  private async Task Connect(NpgsqlConnection connection, CancellationToken ct)
  {
    using var job = CozyDiagnostics.StartWorker(ListenerJob);
    try
    {
      var settings = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("Cozy"))
      {
        Pooling = false,
        KeepAlive = 30,
      };
      connection.ConnectionString = settings.ConnectionString;
      await connection.OpenAsync(ct);
      await using var listen = new NpgsqlCommand("LISTEN cozy_venue_changes", connection);
      await listen.ExecuteNonQueryAsync(ct);
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      job.Outcome = CozyDiagnostics.Cancelled;
      throw;
    }
    catch
    {
      job.Outcome = CozyDiagnostics.Error;
      throw;
    }
  }

  private async Task Dispatch(HashSet<Guid> venues, bool directoryChanged, bool malformed, CancellationToken ct)
  {
    using var job = CozyDiagnostics.StartWorker("venue_dispatch");
    try
    {
      if (directoryChanged)
      {
        await hub.Clients.All.SendAsync(VenueUpdateEvents.Resync, ct);
      }
      else
      {
        foreach (var venueId in venues)
        {
          await hub.Clients.Group(venueId.ToString("D")).SendAsync(VenueUpdateEvents.VenueChanged, venueId, ct);
        }
      }
      if (malformed)
      {
        job.Outcome = CozyDiagnostics.InvalidMessage;
        logger.LogWarning("Malformed venue notification triggered a directory resync.");
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      job.Outcome = CozyDiagnostics.Cancelled;
      throw;
    }
    catch
    {
      job.Outcome = CozyDiagnostics.Error;
      throw;
    }
  }
}
