namespace Cozy.Api.Features.Media;

using Cozy.Application.Abstractions;
using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Media;
using Cozy.Domain.Features.Feed;
using Cozy.Domain.Features.Media;
using Cozy.Domain.Features.Identity;
using Cozy.Infrastructure.Features.Media;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Authorize]
[Route("api/v2/media")]
public sealed class MediaController(MediaService media, ICurrentUser caller, IUnitOfWork work, IFileStorage files) : ControllerBase
{
  [HttpPost("uploads")]
  [EndpointName("CreateMediaUpload")]
  public async Task<IActionResult> Create(CreateMediaUpload request, CancellationToken ct)
  {
    var result = await media.CreateAsync(caller.UserId, Request.Headers["Idempotency-Key"].ToString(), request, ct);
    return StatusCode(201, ApiResponse<MediaUploadSession>.Ok(result));
  }

  [HttpPut("uploads/{id:guid}/content")]
  [EndpointName("UploadMediaContent")]
  [RequestSizeLimit(MediaAsset.MaximumBytes)]
  public async Task<IActionResult> Upload(Guid id, CancellationToken ct)
  {
    await media.UploadAsync(id, caller.UserId, Request.Body, ct);
    return NoContent();
  }

  [HttpPost("uploads/{id:guid}/complete")]
  [EndpointName("CompleteMediaUpload")]
  public async Task<IActionResult> Complete(Guid id, CancellationToken ct)
  {
    return StatusCode(202, ApiResponse<MediaStatusDetails>.Ok(await media.CompleteAsync(id, caller.UserId, ct)));
  }

  [HttpGet("{id:guid}/status")]
  [EndpointName("GetMediaStatus")]
  public async Task<IActionResult> Status(Guid id, CancellationToken ct)
  {
    return Ok(ApiResponse<MediaStatusDetails>.Ok(await media.StatusAsync(id, caller.UserId, ct)));
  }

  [HttpDelete("{id:guid}")]
  [EndpointName("DeleteMedia")]
  public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
  {
    await media.DeleteAsync(id, caller.UserId, ct);
    return NoContent();
  }

  [AllowAnonymous]
  [HttpGet("{id:guid}/{type}")]
  [EndpointName("GetMediaContent")]
  public async Task<IActionResult> Content(Guid id, string type, [FromQuery] int version = 1, CancellationToken ct = default)
  {
    var asset = await work.Repository<MediaAsset>().FindAsync(x => x.Id == id && x.Status == MediaStatus.Ready && x.Purpose == MediaPurpose.Feed, ct);
    var published = asset?.PostId is { } postId && await work.Repository<Post>().Query().AnyAsync(
      p => p.Id == new PostId(postId) && p.Status == PostStatus.Published && p.Visibility == PostVisibility.Public, ct);
    var privateAccess = caller.IsAuthenticated && asset is not null && (asset.OwnerId == caller.UserId ||
      await work.Repository<User>().Query().AnyAsync(x => x.Id == new UserId(caller.UserId) && x.Role == UserRole.Admin, ct));
    if (asset is null || (!published && !privateAccess))
    {
      throw new FeedException("Media not found.", 404);
    }
    var variant = await work.Repository<MediaVariant>().FindAsync(x => x.MediaId == id && x.Type == type && x.Version == version, ct);
    var stream = variant is null ? null : await files.OpenReadAsync(variant.Key, ct);
    if (stream is null)
    {
      throw new FeedException("Media not found.", 404);
    }
    Response.Headers.CacheControl = "private, no-store";
    return File(stream, "image/webp");
  }
}
