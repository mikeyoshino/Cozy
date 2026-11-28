namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Application.Features.Chat;
using Cozy.Infrastructure.Persistence;

public sealed class PostgresConversationRouting(CozyDbContext db) : IConversationRouting
{
  public Task<ConversationRoute?> FindAsync(Guid conversationId, CancellationToken cancellationToken) =>
    db.Conversations.AsNoTracking().Where(room => room.Id == conversationId)
      .Select(room => new ConversationRoute(room.Id, room.Kind, room.DirectLowUserId, room.DirectHighUserId, room.PartyId))
      .SingleOrDefaultAsync(cancellationToken);
}
