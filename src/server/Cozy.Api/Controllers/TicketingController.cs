namespace Cozy.Api.Controllers;

using Cozy.Contracts.Ticketing.CheckInTicket;
using Cozy.Contracts.Ticketing.PurchaseTicket;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class TicketingController(ISender sender) : ApiControllerBase
{
  [HttpPost(PurchaseTicketCommand.RouteTemplate)]
  [Authorize]
  public async Task<IActionResult> Purchase(
    [FromBody] PurchaseTicketCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpPost(CheckInTicketCommand.RouteTemplate)]
  [Authorize(Policy = "StoreOnly")]
  public async Task<IActionResult> CheckIn(
    [FromBody] CheckInTicketCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));
}
