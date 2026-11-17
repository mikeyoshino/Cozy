namespace Cozy.Api.Features.Venues;

using Cozy.Contracts.Features.Venues.CreateVenue;
using Cozy.Contracts.Features.Venues.GetVenue;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class VenuesController(ISender sender) : ApiControllerBase
{
  [HttpPost(CreateVenueCommand.RouteTemplate)]
  [EndpointName(CreateVenueCommand.RouteName)]
  [Authorize]
  public async Task<IActionResult> Create(
    [FromBody] CreateVenueCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpGet(GetVenueQuery.RouteTemplate)]
  [EndpointName(GetVenueQuery.RouteName)]
  [AllowAnonymous]
  public async Task<IActionResult> Get(
    [FromRoute] Guid venueId,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(new GetVenueQuery(venueId), cancellationToken));
}
