namespace Cozy.Api.Features.Artists;

using Cozy.Application.Features.Gigs;
using Cozy.Contracts.Features.Gigs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/artists")]
public sealed class ArtistReviewController(IScheduleService schedules) : ApiControllerBase
{
  [HttpGet("pending")]
  [EndpointName("artist-review-queue")]
  public async Task<IActionResult> Queue(CancellationToken ct)
  {
    return ToActionResult(await schedules.PendingArtists(ct));
  }

  [HttpPost("{id:guid}/approve")]
  [EndpointName("artist-review-approve")]
  public async Task<IActionResult> Approve(Guid id, ApproveArtist input, CancellationToken ct)
  {
    return ToActionResult(await schedules.Approve(id, input.Version, ct));
  }
}
