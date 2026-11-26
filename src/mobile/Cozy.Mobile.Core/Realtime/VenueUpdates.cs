namespace Cozy.Mobile.Core.Realtime;

using System.Threading.Channels;
using Cozy.Contracts.Features.Venues;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;

public sealed class VenueUpdates(Uri baseUri, ILogger<VenueUpdates> logger) : IVenueUpdates
{
  public IVenueSubscription Subscribe(Action<Guid?> changed)
  {
    return new Subscription(new Uri(baseUri, VenueUpdateEvents.Route), changed, logger);
  }

  private sealed class Subscription : IVenueSubscription
  {
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(1);
    private readonly CancellationTokenSource _lifetime = new();
    private HashSet<Guid> _wanted = [];
    private int _disposed;

    public Subscription(Uri endpoint, Action<Guid?> changed, ILogger logger)
    {
      _ = Task.Run(() => ListenAsync(endpoint, changed, logger));
    }

    public void Watch(IEnumerable<Guid> venueIds)
    {
      var wanted = venueIds.ToHashSet();
      if (!Volatile.Read(ref _wanted).SetEquals(wanted))
      {
        Volatile.Write(ref _wanted, wanted);
        _wake.Writer.TryWrite(true);
      }
    }

    public void Dispose()
    {
      if (Interlocked.Exchange(ref _disposed, 1) == 0)
      {
        _lifetime.Cancel();
      }
    }

    private async Task ListenAsync(Uri endpoint, Action<Guid?> changed, ILogger logger)
    {
      var token = _lifetime.Token;
      var retrySeconds = 1;
      try
      {
        while (!token.IsCancellationRequested)
        {
          try
          {
            await using var connection = new HubConnectionBuilder().WithUrl(endpoint).Build();
            connection.On<Guid>(VenueUpdateEvents.VenueChanged, id =>
            {
              if (!token.IsCancellationRequested && Volatile.Read(ref _wanted).Contains(id))
              {
                changed(id);
              }
            });
            connection.On(VenueUpdateEvents.Resync, () =>
            {
              if (!token.IsCancellationRequested)
              {
                changed(null);
              }
            });
            connection.Closed += _ =>
            {
              _wake.Writer.TryWrite(true);
              return Task.CompletedTask;
            };
            await connection.StartAsync(token);
            retrySeconds = 1;
            HashSet<Guid> joined = [];
            var first = true;
            while (connection.State == HubConnectionState.Connected)
            {
              var wanted = Volatile.Read(ref _wanted);
              foreach (var ids in joined.Except(wanted).Chunk(100))
              {
                await connection.InvokeAsync(VenueUpdateEvents.Watch, ids, false, token);
              }

              var added = wanted.Except(joined).Chunk(100).ToArray();
              foreach (var ids in added)
              {
                await connection.InvokeAsync(VenueUpdateEvents.Watch, ids, true, token);
              }

              joined = wanted;
              if ((first || added.Length > 0) && !token.IsCancellationRequested)
              {
                // Close the gap between the original HTTP snapshot and membership in the group.
                changed(null);
                first = false;
              }
              await _wake.Reader.ReadAsync(token);
            }
          }
          catch (Exception exception) when (!token.IsCancellationRequested)
          {
            logger.LogDebug(exception, "Venue updates disconnected");
          }

          await Task.Delay(TimeSpan.FromSeconds(retrySeconds), token);
          retrySeconds = Math.Min(retrySeconds * 2, 30);
        }
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested)
      {
        // The page released its subscription.
      }
      finally
      {
        _lifetime.Dispose();
      }
    }
  }
}
