namespace Cozy.Club.Api.Features.Venues;

using Cozy.Api.Shared.Controllers;
using Cozy.Contracts.Club;
using Cozy.Infrastructure.Features.Venues;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/club/venues/{venueId:guid}/floor-plans")]
public sealed class FloorPlansController(FloorPlanService plans) : ApiControllerBase
{
  [HttpGet]
  [EndpointName("club-floor-plans")]
  public async Task<IActionResult> List(Guid venueId, CancellationToken ct)
  {
    return ToActionResult(await plans.ListAsync(venueId, ct));
  }

  [HttpPut("{id:guid}")]
  [EndpointName("club-save-floor-plan")]
  public async Task<IActionResult> Save(Guid venueId, Guid id, FloorPlanDetails input, CancellationToken ct)
  {
    return ToActionResult(await plans.SaveAsync(venueId, id, input, ct));
  }
}
