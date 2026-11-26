namespace Cozy.Api.Features.Ticketing;

using Cozy.Api.Features.Bookings;
using Cozy.Contracts.Features.Ticketing.PurchaseTicket;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

[ApiController]
public sealed class TicketingController(ISender sender) : ApiControllerBase
{
  [HttpPost(PurchaseTicketCommand.RouteTemplate)]
  [EnableRateLimiting(BookingWriteLimit.Policy)]
  [EndpointName(PurchaseTicketCommand.RouteName)]
  [Authorize]
  public async Task<IActionResult> Purchase(
    [FromBody] PurchaseTicketCommand command,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(command, cancellationToken));
  }
}
