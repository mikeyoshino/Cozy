namespace Cozy.Api.Features.Ticketing;

using Cozy.Contracts.Features.Ticketing.CheckInTicket;
using Cozy.Contracts.Features.Ticketing.PurchaseTicket;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class TicketingController(ISender sender) : ApiControllerBase
{
  [HttpPost(PurchaseTicketCommand.RouteTemplate)]
  [EndpointName(PurchaseTicketCommand.RouteName)]
  [Authorize]
  public async Task<IActionResult> Purchase(
    [FromBody] PurchaseTicketCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpPost(CheckInTicketCommand.RouteTemplate)]
  [EndpointName(CheckInTicketCommand.RouteName)]
  [Authorize(Policy = "StoreOnly")]
  public async Task<IActionResult> CheckIn(
    [FromBody] CheckInTicketCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));
}
