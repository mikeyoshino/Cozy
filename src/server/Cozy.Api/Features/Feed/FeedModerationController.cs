namespace Cozy.Api.Features.Feed;

using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Feed.V2;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Authorize]
[Route("api/v1/moderation")]
public sealed class FeedModerationController(FeedService feed) : ControllerBase
{
  private IActionResult Envelope<T>(T data)
  {
    return Ok(ApiResponse<T>.Ok(data));
  }

  [HttpGet("posts")]
  [EndpointName("feed-moderation-1")]
  public async Task<IActionResult> Posts([FromQuery] FeedQuery query, CancellationToken ct)
  {
    return Envelope(await feed.Feed(query, ct, admin: true));
  }

  [HttpGet("posts/{id:guid}")]
  [EndpointName("feed-moderation-2")]
  public async Task<IActionResult> Post(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.AdminPost(id, ct));
  }

  [HttpGet("posts/{id:guid}/audit")]
  [EndpointName("feed-moderation-3")]
  public async Task<IActionResult> Audit(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.Audits(id, ct));
  }

  [HttpGet("reports/{id:guid}/audit")]
  [EndpointName("feed-moderation-4")]
  public async Task<IActionResult> ReportAudit(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.Audits(id, ct));
  }

  [HttpPost("posts/{id:guid}/remove")]
  [EndpointName("feed-moderation-5")]
  public async Task<IActionResult> Remove(Guid id, ModerationInput request, CancellationToken ct)
  {
    return Envelope(await feed.Moderate(id, request, false, ct));
  }

  [HttpPost("posts/{id:guid}/restore")]
  [EndpointName("feed-moderation-6")]
  public async Task<IActionResult> Restore(Guid id, ModerationInput request, CancellationToken ct)
  {
    return Envelope(await feed.Moderate(id, request, true, ct));
  }

  [HttpGet("reports")]
  [EndpointName("feed-moderation-7")]
  public async Task<IActionResult> Reports([FromQuery] string? status, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default)
  {
    return Envelope(await feed.Reports(status, cursor, limit, ct));
  }

  [HttpGet("reports/{id:guid}")]
  [EndpointName("feed-moderation-8")]
  public async Task<IActionResult> Report(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.ReportDetail(id, ct));
  }

  [HttpPost("reports/{id:guid}/assign")]
  [EndpointName("feed-moderation-9")]
  public async Task<IActionResult> Assign(Guid id, ModerationInput request, CancellationToken ct)
  {
    return Envelope(await feed.ManageReport(id, request, true, ct));
  }

  [HttpPost("reports/{id:guid}/resolve")]
  [EndpointName("feed-moderation-10")]
  public async Task<IActionResult> Resolve(Guid id, ModerationInput request, CancellationToken ct)
  {
    return Envelope(await feed.ManageReport(id, request, false, ct));
  }

}

