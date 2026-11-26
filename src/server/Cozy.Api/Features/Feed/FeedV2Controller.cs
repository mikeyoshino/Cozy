namespace Cozy.Api.Features.Feed;

using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Feed.V2;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Authorize]
public sealed class FeedV2Controller(FeedService feed) : ControllerBase
{
  private IActionResult Envelope<T>(T data, int status = 200)
  {
    return StatusCode(status, ApiResponse<T>.Ok(data));
  }

  [HttpGet("api/v2/feed")]
  [EndpointName("feed-v2-1")]
  public async Task<IActionResult> Feed([FromQuery] FeedQuery query, CancellationToken ct)
  {
    return Envelope(await feed.Feed(query, ct));
  }

  [HttpGet("api/v2/feed/posts/{id:guid}")]
  [EndpointName("feed-v2-2")]
  public async Task<IActionResult> Get(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.Get(id, ct));
  }

  [HttpPost("api/v2/feed/posts")]
  [EndpointName("feed-v2-3")]
  public async Task<IActionResult> Create(CreateFeedPost request, [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken ct)
  {
    var result = await feed.Create(request, key, ct);
    return Envelope(result, result.Status == "Published" ? 201 : 202);
  }

  [HttpGet("api/v2/feed/posts/{id:guid}/status")]
  [EndpointName("feed-v2-4")]
  public async Task<IActionResult> Status(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.Status(id, ct));
  }

  [HttpPost("api/v2/feed/posts/{id:guid}/retry")]
  [EndpointName("feed-v2-5")]
  public async Task<IActionResult> Retry(Guid id, VersionInput request, CancellationToken ct)
  {
    return Envelope(await feed.Retry(id, request.ExpectedVersion, ct), 202);
  }

  [HttpDelete("api/v2/feed/posts/{id:guid}")]
  [EndpointName("feed-v2-6")]
  public async Task<IActionResult> Delete(Guid id, [FromQuery] long expectedVersion, CancellationToken ct)
  {
    await feed.Delete(id, expectedVersion, ct);
    return NoContent();
  }

  [HttpGet("api/v2/feed/people")]
  [EndpointName("feed-v2-7")]
  public async Task<IActionResult> People([FromQuery] string? q, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default)
  {
    return Envelope(await feed.People(q, cursor, limit, ct));
  }

  [HttpGet("api/v2/feed/people/me")]
  [EndpointName("feed-v2-8")]
  public async Task<IActionResult> Me(CancellationToken ct)
  {
    return Envelope(await feed.Me(ct));
  }

  [HttpGet("api/v2/feed/people/{id:guid}")]
  [EndpointName("feed-v2-9")]
  public async Task<IActionResult> Profile(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.Profile(id, ct));
  }

  [HttpGet("api/v2/feed/people/{id:guid}/posts")]
  [EndpointName("feed-v2-10")]
  public async Task<IActionResult> ProfilePosts(Guid id, [FromQuery] FeedQuery query, CancellationToken ct)
  {
    return Envelope(await feed.Feed(query, ct, author: id));
  }

  [HttpGet("api/v2/feed/venues")]
  [EndpointName("feed-v2-11")]
  public async Task<IActionResult> Venues([FromQuery] string? q, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default)
  {
    return Envelope(await feed.Venues(q, cursor, limit, ct));
  }

  [HttpPut("api/v2/feed/posts/{id:guid}/likes/me")]
  [EndpointName("feed-v2-12")]
  public async Task<IActionResult> Like(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.React(id, true, false, ct));
  }

  [HttpDelete("api/v2/feed/posts/{id:guid}/likes/me")]
  [EndpointName("feed-v2-13")]
  public async Task<IActionResult> Unlike(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.React(id, false, false, ct));
  }

  [HttpGet("api/v2/feed/posts/{id:guid}/likes")]
  [EndpointName("feed-v2-14")]
  public async Task<IActionResult> Likes(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default)
  {
    return Envelope(await feed.Likes(id, cursor, limit, ct));
  }

  [HttpGet("api/v2/feed/posts/{id:guid}/comments")]
  [EndpointName("feed-v2-15")]
  public async Task<IActionResult> Comments(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default)
  {
    return Envelope(await feed.Comments(id, false, cursor, limit, ct));
  }

  [HttpGet("api/v2/feed/comments/{id:guid}/replies")]
  [EndpointName("feed-v2-16")]
  public async Task<IActionResult> Replies(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default)
  {
    return Envelope(await feed.Comments(id, true, cursor, limit, ct));
  }

  [HttpPost("api/v2/feed/posts/{id:guid}/comments")]
  [EndpointName("feed-v2-17")]
  public async Task<IActionResult> AddComment(Guid id, CreateFeedComment request, [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken ct)
  {
    return Envelope(await feed.AddComment(id, request, key, ct), 201);
  }

  [HttpPut("api/v2/feed/comments/{id:guid}/likes/me")]
  [EndpointName("feed-v2-18")]
  public async Task<IActionResult> LikeComment(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.React(id, true, true, ct));
  }

  [HttpDelete("api/v2/feed/comments/{id:guid}/likes/me")]
  [EndpointName("feed-v2-19")]
  public async Task<IActionResult> UnlikeComment(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.React(id, false, true, ct));
  }

  [HttpPut("api/v2/feed/posts/{id:guid}/saved/me")]
  [EndpointName("feed-v2-20")]
  public async Task<IActionResult> Save(Guid id, CancellationToken ct)
  {
    await feed.Personal(id, "save", true, ct);
    return NoContent();
  }

  [HttpDelete("api/v2/feed/posts/{id:guid}/saved/me")]
  [EndpointName("feed-v2-21")]
  public async Task<IActionResult> Unsave(Guid id, CancellationToken ct)
  {
    await feed.Personal(id, "save", false, ct);
    return NoContent();
  }

  [HttpGet("api/v2/me/feed/saved")]
  [EndpointName("feed-v2-22")]
  public async Task<IActionResult> Saved([FromQuery] FeedQuery query, CancellationToken ct)
  {
    return Envelope(await feed.Feed(query, ct, saved: true));
  }

  [HttpPut("api/v2/feed/posts/{id:guid}/hidden/me")]
  [EndpointName("feed-v2-23")]
  public async Task<IActionResult> Hide(Guid id, CancellationToken ct)
  {
    await feed.Personal(id, "hide", true, ct);
    return NoContent();
  }

  [HttpPut("api/v2/feed/people/{id:guid}/muted/me")]
  [EndpointName("feed-v2-24")]
  public async Task<IActionResult> Mute(Guid id, CancellationToken ct)
  {
    await feed.Relationship(id, "mute", true, ct);
    return NoContent();
  }

  [HttpPut("api/v2/feed/people/{id:guid}/followers/me")]
  [EndpointName("feed-v2-25")]
  public async Task<IActionResult> Follow(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.Relationship(id, "follow", true, ct));
  }

  [HttpDelete("api/v2/feed/people/{id:guid}/followers/me")]
  [EndpointName("feed-v2-26")]
  public async Task<IActionResult> Unfollow(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.Relationship(id, "follow", false, ct));
  }

  [HttpPost("api/v2/feed/posts/{id:guid}/reports")]
  [EndpointName("feed-v2-27")]
  public async Task<IActionResult> Report(Guid id, ReportInput request, [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken ct)
  {
    return Envelope(await feed.Report(id, request, key, ct), 201);
  }

  [HttpGet("api/v2/me/feed/notifications")]
  [EndpointName("feed-v2-28")]
  public async Task<IActionResult> Notifications([FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default)
  {
    return Envelope(await feed.Notifications(cursor, limit, ct));
  }

  [HttpPut("api/v2/me/feed/notifications/{id:guid}/read")]
  [EndpointName("feed-v2-29")]
  public async Task<IActionResult> Read(Guid id, CancellationToken ct)
  {
    return Envelope(await feed.Read(id, ct));
  }

  [HttpPost("api/v2/me/feed/notifications/read-all")]
  [EndpointName("feed-v2-30")]
  public async Task<IActionResult> ReadAll(ReadAllInput request, CancellationToken ct)
  {
    return Envelope(await feed.ReadAll(request, ct));
  }

}

