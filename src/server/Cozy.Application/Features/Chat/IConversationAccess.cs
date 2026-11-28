namespace Cozy.Application.Features.Chat;

using Cozy.Domain.Features.Chat;

public enum ConversationPermission { History, Send, Attachment, Delivery }

public interface IConversationAccess
{
  Task<ApiError?> CheckAsync(Conversation conversation, UserId actor, ConversationPermission permission, CancellationToken cancellationToken);
}
