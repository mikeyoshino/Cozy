namespace Cozy.Club.Api.Features.Ticketing;

using Cozy.Api.Shared.Controllers;
using Cozy.Contracts.Features.Ticketing.CheckInTicket;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class TicketingController(ISender sender) : ApiControllerBase
{
  [HttpPost(CheckInTicketCommand.RouteTemplate)]
  [EndpointName(CheckInTicketCommand.RouteName)]
  public async Task<IActionResult> CheckIn(
    [FromBody] CheckInTicketCommand command,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(command, cancellationToken));
  }
}
