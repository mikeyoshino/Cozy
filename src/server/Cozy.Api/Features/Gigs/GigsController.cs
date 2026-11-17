namespace Cozy.Api.Features.Gigs;

using Cozy.Contracts.Features.Gigs.CreateGig;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class GigsController(ISender sender) : ApiControllerBase
{
  [HttpPost(CreateGigCommand.RouteTemplate)]
  [EndpointName(CreateGigCommand.RouteName)]
  [Authorize]
  public async Task<IActionResult> Create(
    [FromRoute] Guid venueId,
    [FromBody] CreateGigCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command with { VenueId = venueId }, cancellationToken));

  [HttpGet(GetVenueScheduleQuery.RouteTemplate)]
  [EndpointName(GetVenueScheduleQuery.RouteName)]
  [AllowAnonymous]
  public async Task<IActionResult> Schedule(
    [FromRoute] Guid venueId,
    [FromQuery] DateOnly? from,
    [FromQuery] DateOnly? to,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(new GetVenueScheduleQuery(venueId, from, to), cancellationToken));
}
