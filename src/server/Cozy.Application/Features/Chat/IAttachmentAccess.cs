namespace Cozy.Application.Features.Chat;

using Cozy.Domain.Features.Chat;

public interface IAttachmentAccess
{
  Task<ChatAttachment?> ReadyOwnedAsync(Guid id, Guid conversationId, UserId actor, CancellationToken cancellationToken);
  Task BindAsync(ChatAttachment attachment, ChatMessage message, CancellationToken cancellationToken);
}
