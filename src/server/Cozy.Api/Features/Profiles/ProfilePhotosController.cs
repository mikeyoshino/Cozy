namespace Cozy.Api.Features.Profiles;

using Cozy.Application.Abstractions;
using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Media;
using Cozy.Contracts.Features.Profiles;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Media;
using Cozy.Domain.Features.Profiles;
using Cozy.Infrastructure.Features.Media;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public sealed record PublishProfilePhoto(int Position, bool Avatar = false);

[ApiController, Authorize]
public sealed class ProfilePhotosController(MediaService media, IUnitOfWork work, ICurrentUser caller,
  ISocialTransactionLocks locks, IFileStorage files, IFeedTransactionLocks mediaLocks,
  PublicProfilePhotoRetry photoRetry) : ApiControllerBase
{
  [HttpPost(ProfilePhotoRoutes.Create)]
  [EndpointName(ProfilePhotoRoutes.CreateName)]
  public async Task<IActionResult> Create(CreateMediaUpload request, CancellationToken ct)
  {
    var result = await media.CreateAsync(caller.UserId, Request.Headers["Idempotency-Key"].ToString(), request, ct, MediaPurpose.PublicProfile);
    return ToActionResult<MediaUploadSession>(result with { UploadUrl = $"/api/v1/profiles/me/photos/{result.MediaId:D}/content" });
  }
  [HttpPut(ProfilePhotoRoutes.Upload), RequestSizeLimit(MediaAsset.MaximumBytes)]
  [EndpointName(ProfilePhotoRoutes.UploadName)]
  public async Task<IActionResult> Upload(Guid id, CancellationToken ct)
  {
    await media.UploadAsync(id, caller.UserId, Request.Body, ct, MediaPurpose.PublicProfile);
    return NoContent();
  }
  [HttpPost(ProfilePhotoRoutes.Complete)]
  [EndpointName(ProfilePhotoRoutes.CompleteName)]
  public async Task<IActionResult> Complete(Guid id, CancellationToken ct) =>
    ToActionResult<MediaStatusDetails>(await media.CompleteAsync(id, caller.UserId, ct, MediaPurpose.PublicProfile));
  [HttpGet(ProfilePhotoRoutes.Status)]
  [EndpointName(ProfilePhotoRoutes.StatusName)]
  public async Task<IActionResult> Status(Guid id, CancellationToken ct) =>
    ToActionResult<MediaStatusDetails>(await media.StatusAsync(id, caller.UserId, ct, MediaPurpose.PublicProfile));
  [HttpPost(ProfilePhotoRoutes.Retry)]
  [EndpointName(ProfilePhotoRoutes.RetryName)]
  public async Task<IActionResult> Retry(Guid id, [FromBody] RetryPublicProfilePhoto request, CancellationToken ct)
  {
    await photoRetry.RetryAsync(id, caller.UserId, request.ExpectedVersion, ct);
    return NoContent();
  }
  [HttpPost(ProfilePhotoRoutes.Publish)]
  [EndpointName(ProfilePhotoRoutes.PublishName)]
  public async Task<IActionResult> Publish(Guid id, PublishProfilePhoto request, CancellationToken ct)
  {
    if (request.Position is < 0 or > 8) throw new FeedException("Choose a photo position from zero to eight.", 400);
    await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockProfileAsync(caller.UserId, ct);
      await mediaLocks.LockAsync($"media:{id}", ct);
      var owner = new UserId(caller.UserId);
      if (!await work.Repository<MediaAsset>().Query().AnyAsync(x => x.Id == id && x.OwnerId == caller.UserId && x.Status == MediaStatus.Ready &&
          x.Purpose == MediaPurpose.PublicProfile, ct)) throw new FeedException("Processed profile image required.", 409);
      var existing = await work.Repository<PublicProfilePhoto>().FindAsync(x => x.UserId == owner && x.MediaId == id, ct);
      if (existing is null)
      {
        var positions = await work.Repository<PublicProfilePhoto>().Query().Where(x => x.UserId == owner).Select(x => x.Position).ToArrayAsync(ct);
        if (positions.Length >= 9) throw new FeedException("Public gallery is full.", 409);
        var position = positions.Contains(request.Position) ? Enumerable.Range(0, 9).First(x => !positions.Contains(x)) : request.Position;
        work.Repository<PublicProfilePhoto>().Add(PublicProfilePhoto.Create(owner, id, position));
      }
      if (request.Avatar)
      {
        var profile = await work.Repository<UserProfile>().FindByKeyAsync([owner], ct) ?? throw new FeedException("Complete your profile first.", 409);
        profile.SetAvatar(id);
      }
      await work.SaveChangesAsync(ct);
      return true;
    }, ct);
    return ToActionResult<OperationReceipt>(new OperationReceipt(true));
  }
  [HttpDelete(ProfilePhotoRoutes.Remove)]
  [EndpointName(ProfilePhotoRoutes.RemoveName)]
  public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
  {
    await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockProfileAsync(caller.UserId, ct);
      var owner = new UserId(caller.UserId);
      var photo = await work.Repository<PublicProfilePhoto>().FindAsync(x => x.UserId == owner && x.MediaId == id, ct);
      if (photo is not null) work.Repository<PublicProfilePhoto>().Remove(photo);
      var profile = await work.Repository<UserProfile>().FindByKeyAsync([owner], ct);
      if (profile?.AvatarMediaId == id) profile.SetAvatar(null);
      await work.SaveChangesAsync(ct);
      return true;
    }, ct);
    return NoContent();
  }
  [AllowAnonymous]
  [HttpGet(ProfilePhotoRoutes.Content)]
  [EndpointName(ProfilePhotoRoutes.ContentName)]
  public async Task<IActionResult> Content(Guid id, [FromQuery] string variant = "thumbnail", CancellationToken ct = default)
  {
    if (variant is not ("thumbnail" or "medium" or "large")) throw new FeedException("Invalid image variant.", 400);
    if (!await work.Repository<PublicProfilePhoto>().Query().AnyAsync(x => x.MediaId == id, ct) ||
        !await work.Repository<MediaAsset>().Query().AnyAsync(x => x.Id == id && x.Purpose == MediaPurpose.PublicProfile && x.Status == MediaStatus.Ready, ct))
      throw new FeedException("Photo not found.", 404);
    var image = await work.Repository<MediaVariant>().FindAsync(x => x.MediaId == id && x.Type == variant && x.Version == 1, ct);
    var stream = image is null ? null : await files.OpenReadAsync(image.Key, ct);
    if (stream is null) throw new FeedException("Photo not found.", 404);
    Response.Headers.CacheControl = "no-store";
    return File(stream, "image/webp");
  }
}
