namespace Cozy.Api.Features.Realtime;

using Microsoft.AspNetCore.SignalR;
using Cozy.Contracts.Features.Venues;

/// <summary>Publishes invalidations for public venue data. Booking details stay on the authenticated HTTP endpoints.</summary>
public sealed class VenueHub : Hub
{
  [HubMethodName(VenueUpdateEvents.Watch)]
  public async Task Watch(Guid[] venueIds, bool subscribe)
  {
    if (venueIds.Length > 100)
    {
      throw new HubException("Up to 100 venues may be subscribed per request.");
    }

    foreach (var venueId in venueIds.Distinct())
    {
      var group = venueId.ToString("D");
      if (subscribe)
      {
        await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
      }
      else
      {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
      }
    }
  }
}
