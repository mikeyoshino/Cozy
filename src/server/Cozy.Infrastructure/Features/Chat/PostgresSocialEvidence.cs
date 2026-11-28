namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Application.Features.Feed;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Feed;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Media;
using Cozy.Infrastructure.Persistence;

public sealed class PostgresSocialEvidence(CozyDbContext db, ISocialTransactionLocks locks, IFileStorage files, TimeProvider clock)
{
  public Task<Result<MessageDto>> InspectAsync(Guid actorId, Guid reportId, CancellationToken ct) =>
    db.ExecuteInTransactionAsync<Result<MessageDto>>(async () =>
    {
      await locks.LockAsync($"social-report:{reportId:N}", ct);
      var authorization = await AuthorizedReportAsync(actorId, reportId, ct);
      if (!authorization.IsSuccess) return authorization.Error!;
      var report = authorization.Value!;
      var message = await db.ChatMessages.AsNoTracking().SingleOrDefaultAsync(x => x.Id == report.MessageId &&
        x.ConversationId == report.ConversationId && x.SenderId == report.TargetUserId, ct);
      if (message is null) return ApiError.From(CommonErrorCode.NotFound);
      await AuditAsync(actorId, report, "inspect-message", ct);
      return new MessageDto(message.Id, message.ConversationId, message.SenderId.Value, message.ClientMessageId,
        message.Sequence, message.SavedAt, message.Text, message.AttachmentId);
    }, ct, result => result.IsSuccess);

  public Task<Result<AttachmentContentPermit>> InspectImageAsync(Guid actorId, Guid reportId, string variant, CancellationToken ct) =>
    db.ExecuteInTransactionAsync<Result<AttachmentContentPermit>>(async () =>
    {
      await locks.LockAsync($"social-report:{reportId:N}", ct);
      var authorization = await AuthorizedReportAsync(actorId, reportId, ct);
      if (!authorization.IsSuccess) return authorization.Error!;
      if (variant is not ("thumbnail" or "medium" or "large")) return ApiError.From(CommonErrorCode.ValidationFailed);
      var report = authorization.Value!;
      var image = await ImageAsync(report, null, variant, ct);
      return image is null ? ApiError.From(CommonErrorCode.NotFound) :
        new AttachmentContentPermit(image.AttachmentId, "image/webp", variant, report.Version);
    }, ct, result => result.IsSuccess);

  public async Task<Stream?> OpenImageAsync(Guid actorId, Guid reportId, AttachmentContentPermit permit, CancellationToken ct)
  {
    var key = await db.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"social-report:{reportId:N}", ct);
      var authorization = await AuthorizedReportAsync(actorId, reportId, ct);
      if (!authorization.IsSuccess) throw new FeedException(authorization.Error!.Message, authorization.Error.Status);
      var report = authorization.Value!;
      if (report.Version != permit.Version || permit.ContentType != "image/webp" ||
          permit.Variant is not ("thumbnail" or "medium" or "large"))
        throw new FeedException("Report evidence authorization changed.", 409);
      var image = await ImageAsync(report, permit.AttachmentId, permit.Variant, ct)
        ?? throw new FeedException("Reported image not found.", 404);
      await AuditAsync(actorId, report, "inspect-private-image", ct);
      return image.Key;
    }, ct);
    var stream = await files.OpenReadAsync(key, ct);
    if (stream is null) return null;
    try
    {
      var authorization = await AuthorizedReportAsync(actorId, reportId, ct);
      if (!authorization.IsSuccess || authorization.Value!.Version != permit.Version ||
          await ImageAsync(authorization.Value, permit.AttachmentId, permit.Variant, ct) is null)
      {
        await stream.DisposeAsync();
        return null;
      }
      return stream;
    }
    catch { await stream.DisposeAsync(); throw; }
  }

  private async Task<Result<SocialReport>> AuthorizedReportAsync(Guid actorId, Guid reportId, CancellationToken ct)
  {
    var actor = new UserId(actorId);
    if (!await db.Users.AsNoTracking().AnyAsync(x => x.Id == actor && x.Role == UserRole.Admin, ct))
      return ApiError.From(CommonErrorCode.Forbidden);
    var report = await db.Set<SocialReport>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == reportId, ct);
    if (report is null || report.MessageId is null || report.ConversationId is null)
      return ApiError.From(CommonErrorCode.NotFound);
    if (report.State != "Claimed" || report.AssignedAdminId != actor)
      return ApiError.From(CommonErrorCode.Conflict);
    return report;
  }

  private Task<ImageRow?> ImageAsync(SocialReport report, Guid? attachmentId, string variant, CancellationToken ct) =>
    (from message in db.ChatMessages.AsNoTracking()
     join attachment in db.ChatAttachments.AsNoTracking() on message.AttachmentId equals (Guid?)attachment.Id
     join media in db.Set<MediaAsset>().AsNoTracking() on attachment.MediaId equals media.Id
     join image in db.Set<MediaVariant>().AsNoTracking() on media.Id equals image.MediaId
     where message.Id == report.MessageId && message.ConversationId == report.ConversationId && message.SenderId == report.TargetUserId &&
       attachment.MessageId == message.Id && attachment.ConversationId == message.ConversationId && attachment.OwnerId == message.SenderId &&
       (attachmentId == null || attachment.Id == attachmentId) && media.Purpose == MediaPurpose.PrivateChat &&
       media.PrivateConversationId == message.ConversationId && media.ChatMessageId == message.Id && media.Status == MediaStatus.Ready &&
       image.Type == variant && image.Version == 1
     select new ImageRow(attachment.Id, image.Key)).SingleOrDefaultAsync(ct);

  private async Task AuditAsync(Guid actorId, SocialReport report, string action, CancellationToken ct)
  {
    db.Add(new ModerationAudit { ActorId = actorId, TargetId = report.Id, Permission = "SocialEvidence",
      Before = report.State, After = action, Reason = "Reported target evidence inspected.", Timestamp = clock.GetUtcNow() });
    await db.SaveChangesAsync(ct);
  }

  private sealed record ImageRow(Guid AttachmentId, string Key);
}
