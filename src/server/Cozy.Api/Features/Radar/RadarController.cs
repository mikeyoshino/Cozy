namespace Cozy.Api.Features.Radar;

using Cozy.Contracts.Features.Radar.SearchRadar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class RadarController(ISender sender) : ApiControllerBase
{
  [HttpGet(SearchRadarQuery.RouteTemplate)]
  [EndpointName(SearchRadarQuery.RouteName)]
  [AllowAnonymous]
  public async Task<IActionResult> Search(
    [FromQuery] double latitude,
    [FromQuery] double longitude,
    [FromQuery] double radiusKm,
    [FromQuery] Guid[]? genreIds,
    [FromQuery] int? take,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(
      new SearchRadarQuery(latitude, longitude, radiusKm, genreIds, take ?? 30),
      cancellationToken));
  }
}
