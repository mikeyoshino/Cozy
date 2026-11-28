namespace Cozy.Application.Features.Chat;

using Cozy.Domain.Features.Chat;

public sealed record ConversationRoute(Guid Id, ConversationKind Kind, UserId? DirectLowUserId, UserId? DirectHighUserId, Guid? PartyId);

public interface IConversationRouting
{
  Task<ConversationRoute?> FindAsync(Guid conversationId, CancellationToken cancellationToken);
}
