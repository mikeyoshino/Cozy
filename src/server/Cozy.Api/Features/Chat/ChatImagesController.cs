namespace Cozy.Api.Features.Chat;

using Cozy.Application.Abstractions;
using Cozy.Application.Features.Chat;
using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Media;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Media;
using Cozy.Infrastructure.Features.Media;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController, Authorize]
public sealed class ChatImagesController(MediaService media, IUnitOfWork work, ICurrentUser caller,
  IConversationAccess access, IFileStorage files) : ApiControllerBase
{
  private async Task<ChatAttachment?> Permit(Guid roomId, Guid? id, bool owned, CancellationToken ct)
  {
    var room = await work.Repository<Conversation>().FindByKeyAsync([roomId], ct)
      ?? throw new FeedException("Conversation not found.", 404);
    var denied = await access.CheckAsync(room, new UserId(caller.UserId), ConversationPermission.Attachment, ct);
    if (denied is not null) throw new FeedException(denied.Message, denied.Status);
    if (id is null) return null;
    var attachment = await work.Repository<ChatAttachment>().FindAsync(x => x.Id == id && x.ConversationId == roomId &&
      x.State != ChatAttachmentState.Deleted && (!owned || x.OwnerId == new UserId(caller.UserId)), ct);
    if (attachment is null) throw new FeedException("Image not found.", 404);
    if (attachment.OwnerId.Value != caller.UserId && attachment.MessageId is null) throw new FeedException("Image not found.", 404);
    var actor = new UserId(caller.UserId);
    if (await work.Repository<UserBlock>().Query().AnyAsync(x => (x.BlockerId == actor && x.BlockedId == attachment.OwnerId) ||
        (x.BlockerId == attachment.OwnerId && x.BlockedId == actor), ct)) throw new FeedException("Image not found.", 404);
    if (!owned && attachment.MessageId is not null)
    {
      var joined = await work.Repository<ConversationMember>().Query().Where(x => x.ConversationId == roomId && x.UserId == actor && x.Active)
        .Select(x => (long?)x.JoinedAtSequence).SingleOrDefaultAsync(ct);
      if (joined is null || !await work.Repository<ChatMessage>().Query().AnyAsync(x => x.Id == attachment.MessageId && x.Sequence > joined, ct))
        throw new FeedException("Image not found.", 404);
    }
    return attachment;
  }

  [HttpPost(ChatAttachmentRoutes.Create)]
  [EndpointName(ChatAttachmentRoutes.CreateName)]
  public async Task<IActionResult> Create(Guid conversationId, [FromBody] CreateMediaUpload request, CancellationToken ct)
  {
    await Permit(conversationId, null, true, ct);
    var result = await media.CreateAsync(caller.UserId, Request.Headers["Idempotency-Key"].ToString(), request, ct, MediaPurpose.PrivateChat, conversationId);
    var attachment = await work.Repository<ChatAttachment>().FindAsync(x => x.MediaId == result.MediaId, ct);
    await Permit(conversationId, attachment!.Id, true, ct);
    return ToActionResult<AttachmentUploadDto>(new AttachmentUploadDto(attachment.Id,
      $"/api/v1/chat/conversations/{conversationId:D}/attachments/{attachment.Id:D}/content", result.ExpiresAt, MediaAsset.MaximumPrivateBytes));
  }
  [HttpPut(ChatAttachmentRoutes.Upload), RequestSizeLimit(MediaAsset.MaximumPrivateBytes)]
  [EndpointName(ChatAttachmentRoutes.UploadName)]
  public async Task<IActionResult> Upload(Guid conversationId, Guid id, CancellationToken ct)
  {
    var attachment = (await Permit(conversationId, id, true, ct))!;
    await media.UploadAsync(attachment.MediaId, caller.UserId, Request.Body, ct, MediaPurpose.PrivateChat);
    await Permit(conversationId, id, true, ct);
    return NoContent();
  }
  [HttpPost(ChatAttachmentRoutes.Complete)]
  [EndpointName(ChatAttachmentRoutes.CompleteName)]
  public async Task<IActionResult> Complete(Guid conversationId, Guid id, CancellationToken ct)
  {
    var attachment = (await Permit(conversationId, id, true, ct))!;
    var status = await media.CompleteAsync(attachment.MediaId, caller.UserId, ct, MediaPurpose.PrivateChat);
    await Permit(conversationId, id, true, ct);
    return ToActionResult<AttachmentStatusDto>(new AttachmentStatusDto(id, status.Status, status.ErrorCode, status.Retryable, status.Version));
  }
  [HttpGet(ChatAttachmentRoutes.Status)]
  [EndpointName(ChatAttachmentRoutes.StatusName)]
  public async Task<IActionResult> Status(Guid conversationId, Guid id, CancellationToken ct)
  {
    var attachment = (await Permit(conversationId, id, true, ct))!;
    var status = await media.StatusAsync(attachment.MediaId, caller.UserId, ct, MediaPurpose.PrivateChat);
    await Permit(conversationId, id, true, ct);
    return ToActionResult<AttachmentStatusDto>(new AttachmentStatusDto(id, status.Status, status.ErrorCode, status.Retryable, status.Version));
  }
  [HttpPost(ChatAttachmentRoutes.Retry)]
  [EndpointName(ChatAttachmentRoutes.RetryName)]
  public async Task<IActionResult> Retry(Guid conversationId, Guid id, RetryMediaRequest request, CancellationToken ct)
  {
    var attachment = (await Permit(conversationId, id, true, ct))!;
    await media.RetryAsync(attachment.MediaId, caller.UserId, request.ExpectedVersion, MediaPurpose.PrivateChat, ct);
    await Permit(conversationId, id, true, ct);
    return NoContent();
  }
  [HttpGet(ChatAttachmentRoutes.Content)]
  [EndpointName(ChatAttachmentRoutes.ContentName)]
  public async Task<IActionResult> Download(Guid conversationId, Guid id, [FromQuery] string variant = "medium", CancellationToken ct = default)
  {
    if (variant is not ("thumbnail" or "medium" or "large")) throw new FeedException("Invalid image variant.", 400);
    var attachment = (await Permit(conversationId, id, false, ct))!;
    if (!await work.Repository<MediaAsset>().Query().AnyAsync(x => x.Id == attachment.MediaId && x.Purpose == MediaPurpose.PrivateChat &&
      x.PrivateConversationId == conversationId && x.Status == MediaStatus.Ready, ct)) throw new FeedException("Image not found.", 404);
    var image = await work.Repository<MediaVariant>().FindAsync(x => x.MediaId == attachment.MediaId && x.Type == variant && x.Version == 1, ct);
    var stream = image is null ? null : await files.OpenReadAsync(image.Key, ct);
    if (stream is null) throw new FeedException("Image not found.", 404);
    try { await Permit(conversationId, id, false, ct); }
    catch { await stream.DisposeAsync(); throw; }
    Response.Headers.CacheControl = "private, no-store";
    Response.Headers.Pragma = "no-cache";
    return File(stream, "image/webp", enableRangeProcessing: false);
  }
}
