namespace Cozy.Api.Features.Media;

using Cozy.Application.Abstractions;
using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Media;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Media;
using Cozy.Domain.Features.Feed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Authorize]
[Route("api/v1/moderation/media")]
public sealed class MediaOperationsController(IUnitOfWork work, ICurrentUser caller, IFeedTransactionLocks locks) : ControllerBase
{
  private async Task RequireAdmin(CancellationToken ct)
  {
    if (!await work.Repository<User>().Query().AnyAsync(x => x.Id == new UserId(caller.UserId) && x.Role == UserRole.Admin, ct))
    {
      throw new FeedException("Platform administrator permission required.", 403);
    }
  }

  [HttpGet("jobs")]
  [EndpointName("feed-media-jobs")]
  public async Task<IActionResult> Jobs([FromQuery] string? status, [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20, CancellationToken ct = default)
  {
    await RequireAdmin(ct);
    if (page < 1 || page > 100000 || pageSize is < 1 or > 50)
    {
      throw new FeedException("Invalid pagination.", 400);
    }
    var query = work.Repository<MediaAsset>().Query().Where(x => x.Purpose == MediaPurpose.Feed);
    if (!string.IsNullOrWhiteSpace(status))
    {
      if (!Enum.TryParse<MediaStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed))
      {
        throw new FeedException("Invalid media status.", 400);
      }
      query = query.Where(x => x.Status == parsed);
    }
    var total = await query.CountAsync(ct);
    var assets = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
      .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
    var items = assets.Select(x => new MediaJobDetails(x.Id, x.OwnerId, x.Status.ToString(), x.Attempts,
      x.ErrorCode, x.CreatedAt, x.Version)).ToArray();
    return Ok(ApiResponse<object>.Ok(new { items, total, page, pageSize }));
  }

  [HttpPost("{id:guid}/retry")]
  [EndpointName("feed-media-retry")]
  public async Task<IActionResult> Retry(Guid id, RetryMediaRequest request, CancellationToken ct)
  {
    await RequireAdmin(ct);
    if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 1000)
    {
      throw new FeedException("A reason of at most 1000 characters is required.", 400);
    }
    await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync("feed-social", ct);
      var attachedPostId = await work.Repository<MediaAsset>().Query().Where(x => x.Id == id)
        .Select(x => x.PostId).SingleOrDefaultAsync(ct);
      Post? post = null;
      if (attachedPostId is { } postId)
      {
        await locks.LockAsync($"post:{postId}", ct);
        post = await work.Repository<Post>().FindAsync(x => x.Id == new PostId(postId), ct);
        if (post?.Status is PostStatus.Deleted or PostStatus.Removed)
        {
          throw new FeedException("Media belongs to an unavailable post.", 409);
        }
      }
      await locks.LockAsync($"media:{id}", ct);
      var asset = await work.Repository<MediaAsset>().FindAsync(x => x.Id == id && x.Purpose == MediaPurpose.Feed, ct)
        ?? throw new FeedException("Media not found.", 404);
      asset.Retry(request.ExpectedVersion);
      if (post?.Status == PostStatus.Failed)
      {
        post.RetryPublication();
      }
      work.Repository<ModerationAudit>().Add(new()
      {
        ActorId = caller.UserId,
        TargetId = id,
        Permission = "FeedMediaRetry",
        Before = "Failed",
        After = "Uploaded",
        Reason = request.Reason.Trim()
      });
      work.Repository<MediaOutboxMessage>().Add(MediaTraceContext.CreateOutbox(id, "ImageProcessingRequested"));
      await work.SaveChangesAsync(ct);
      return true;
    }, ct);
    return Accepted(ApiResponse<object>.Ok(new { mediaId = id, status = "Uploaded" }));
  }
}
