namespace Cozy.Club.Api.Features.Gigs;

using Cozy.Api.Shared.Controllers;
using Cozy.Contracts.Features.Gigs.CreateGig;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class GigsController(ISender sender) : ApiControllerBase
{
  [HttpPost(CreateGigCommand.RouteTemplate)]
  [EndpointName(CreateGigCommand.RouteName)]
  public async Task<IActionResult> Create(
    [FromRoute] Guid venueId,
    [FromBody] CreateGigCommand command,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(command with { VenueId = venueId }, cancellationToken));
  }
}
