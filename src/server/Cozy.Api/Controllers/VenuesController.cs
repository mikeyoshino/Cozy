namespace Cozy.Api.Controllers;

using Cozy.Application.Venues.CreateVenue;
using Cozy.Application.Venues.GetVenue;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class VenuesController(ISender sender) : ApiControllerBase
{
  [HttpPost(CreateVenueCommand.RouteTemplate)]
  [Authorize]
  public async Task<IActionResult> Create(
    [FromBody] CreateVenueCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpGet(GetVenueQuery.RouteTemplate)]
  [AllowAnonymous]
  public async Task<IActionResult> Get(
    [FromRoute] Guid venueId,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(new GetVenueQuery(venueId), cancellationToken));
}
