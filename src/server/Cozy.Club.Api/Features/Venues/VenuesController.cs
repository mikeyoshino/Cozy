namespace Cozy.Club.Api.Features.Venues;

using Cozy.Api.Shared.Controllers;
using Cozy.Contracts.Features.Venues.CreateVenue;
using MediatR;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class VenuesController(ISender sender) : ApiControllerBase
{
  [HttpPost(CreateVenueCommand.RouteTemplate)]
  [EndpointName(CreateVenueCommand.RouteName)]
  public async Task<IActionResult> Create(
    [FromBody] CreateVenueCommand command,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(command, cancellationToken));
  }
}
