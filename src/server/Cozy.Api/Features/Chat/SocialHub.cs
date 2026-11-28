namespace Cozy.Api.Features.Chat;

using Cozy.Application.Features.Chat;
using Cozy.Contracts.Features.Chat;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

[Authorize]
public sealed class SocialHub : Hub
{
  internal static string PrivateChannel(Guid user) => $"social-user:{user:N}";
  public override async Task OnConnectedAsync()
  {
    if (!Guid.TryParse(Context.UserIdentifier, out var actor) || actor == Guid.Empty)
    {
      Context.Abort();
      return;
    }
    await Groups.AddToGroupAsync(Context.ConnectionId, PrivateChannel(actor), Context.ConnectionAborted);
    await base.OnConnectedAsync();
  }
}

public sealed class SignalRSocialNotifier(IHubContext<SocialHub> hub) : ISocialNotifier
{
  public Task NotifyAsync(Guid[] users, SocialInvalidation change, CancellationToken ct) =>
    hub.Clients.Groups(users.Select(SocialHub.PrivateChannel).ToArray()).SendAsync(SocialRealtimeEvents.Changed, change, ct);
}
