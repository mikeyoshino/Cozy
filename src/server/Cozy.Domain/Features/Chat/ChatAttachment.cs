namespace Cozy.Domain.Features.Chat;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Identity;

public enum ChatAttachmentState { Pending, Ready, Failed, Deleted }

public sealed class ChatAttachment
{
  public Guid Id { get; private set; }
  public Guid ConversationId { get; private set; }
  public UserId OwnerId { get; private set; }
  public Guid MediaId { get; private set; }
  public ChatAttachmentState State { get; private set; }
  public Guid? MessageId { get; private set; }
  public void Delete() => State = ChatAttachmentState.Deleted;

  public static ChatAttachment Create(Guid conversationId, UserId ownerId, Guid mediaId)
  {
    if (conversationId == Guid.Empty || ownerId.Value == Guid.Empty || mediaId == Guid.Empty)
      throw new DomainException("chat_invalid", "The attachment input is invalid.");
    return new() { Id = Guid.NewGuid(), ConversationId = conversationId, OwnerId = ownerId, MediaId = mediaId };
  }

  public void MarkReady()
  {
    if (State != ChatAttachmentState.Pending)
      throw new DomainException("chat_attachment_unavailable", "The attachment cannot become ready.");
    State = ChatAttachmentState.Ready;
  }

  public void Bind(UserId ownerId, Guid conversationId, Guid messageId)
  {
    if (OwnerId != ownerId || ConversationId != conversationId || State != ChatAttachmentState.Ready ||
        messageId == Guid.Empty || (MessageId is not null && MessageId != messageId))
      throw new DomainException("chat_attachment_unavailable", "The attachment is unavailable.");
    MessageId = messageId;
  }
}
