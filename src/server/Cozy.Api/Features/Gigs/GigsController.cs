namespace Cozy.Api.Features.Gigs;

using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class GigsController(ISender sender) : ApiControllerBase
{
  [HttpGet(GetVenueScheduleQuery.RouteTemplate)]
  [EndpointName(GetVenueScheduleQuery.RouteName)]
  [AllowAnonymous]
  public async Task<IActionResult> Schedule(
    [FromRoute] Guid venueId,
    [FromQuery] DateOnly? from,
    [FromQuery] DateOnly? to,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(new GetVenueScheduleQuery(venueId, from, to), cancellationToken));
  }
}
