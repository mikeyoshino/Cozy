namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Application.Features.Chat;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Media;
using Cozy.Infrastructure.Persistence;

public sealed class PostgresAttachmentAccess(CozyDbContext db, IFeedTransactionLocks mediaLocks) : IAttachmentAccess
{
  public async Task<ChatAttachment?> ReadyOwnedAsync(Guid id, Guid conversationId, UserId actor, CancellationToken cancellationToken)
  {
    var attachment = await db.ChatAttachments.SingleOrDefaultAsync(value => value.Id == id && value.ConversationId == conversationId &&
      value.OwnerId == actor && value.State != ChatAttachmentState.Deleted && value.State != ChatAttachmentState.Failed && value.MessageId == null, cancellationToken);
    if (attachment is null) return null;
    // Metadata is not readiness: the actual media must be ready, owned, and not published as a feed image.
    var ready = await db.Set<MediaAsset>().AsNoTracking().AnyAsync(media => media.Id == attachment.MediaId &&
      media.Purpose == MediaPurpose.PrivateChat && media.PrivateConversationId == conversationId &&
      media.OwnerId == actor.Value && media.Status == MediaStatus.Ready && media.PostId == null, cancellationToken);
    if (ready && attachment.State == ChatAttachmentState.Pending) attachment.MarkReady();
    return ready ? attachment : null;
  }

  public async Task BindAsync(ChatAttachment attachment, ChatMessage message, CancellationToken cancellationToken)
  {
    await mediaLocks.LockAsync($"media:{attachment.MediaId}", cancellationToken);
    var media = await db.Set<MediaAsset>().SingleOrDefaultAsync(media => media.Id == attachment.MediaId &&
        media.OwnerId == message.SenderId.Value && media.Status == MediaStatus.Ready && media.PostId == null &&
        media.Purpose == MediaPurpose.PrivateChat && media.PrivateConversationId == message.ConversationId, cancellationToken);
    if (media is null)
      throw new DomainException("chat_attachment_unavailable", "The attachment is unavailable.");
    attachment.Bind(message.SenderId, message.ConversationId, message.Id);
    media.BindChat(message.SenderId.Value, message.ConversationId, message.Id);
  }
}
