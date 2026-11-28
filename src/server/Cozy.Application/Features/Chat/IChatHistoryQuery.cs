namespace Cozy.Application.Features.Chat;

using Cozy.Contracts.Features.Chat;

public sealed record ChatHistorySnapshot(Guid ConversationId, long Generation, long JoinedAtSequence, long HighWaterSequence);
public sealed record ConversationListRow(ConversationDto Conversation, long Generation, ConversationListKey Key);

public interface IChatHistoryQuery
{
  Task<Result<ChatHistorySnapshot>> SnapshotAsync(Guid room, UserId actor, CancellationToken cancellationToken);
  Task<MessageDto[]> MessagesAsync(ChatHistorySnapshot snapshot, long? before, long? after, int take, CancellationToken cancellationToken);
  Task<ApiError?> RecheckAsync(ChatHistorySnapshot snapshot, UserId actor, CancellationToken cancellationToken);
  Task<ConversationListRow[]> ListAsync(UserId actor, string section, ConversationListKey? boundary, int take, CancellationToken cancellationToken);
  Task<ConversationDto[]> RefilterAsync(UserId actor, string section, ConversationListRow[] rows, CancellationToken cancellationToken);
}
