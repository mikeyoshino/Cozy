namespace Cozy.Api.Features.Venues;

using Cozy.Contracts.Features.Venues.GetVenue;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class VenuesController(ISender sender) : ApiControllerBase
{
  [HttpGet(GetVenueQuery.RouteTemplate)]
  [EndpointName(GetVenueQuery.RouteName)]
  [AllowAnonymous]
  public async Task<IActionResult> Get(
    [FromRoute] Guid venueId,
    CancellationToken cancellationToken)
  {
    var result = await sender.Send(new GetVenueQuery(venueId), cancellationToken);
    if (result.Value is { CoverImageUrl: { } cover } venue && cover.StartsWith("/media/artists/", StringComparison.Ordinal))
    {
      var url = UriHelper.BuildAbsolute(Request.Scheme, Request.Host, Request.PathBase, cover);
      return ToActionResult<GetVenueResponse>(venue with { CoverImageUrl = url });
    }
    return ToActionResult(result);
  }
}
