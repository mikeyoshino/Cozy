namespace Cozy.Application.Features.Chat.GetMessages;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.GetMessages;

public sealed class GetMessagesHandler(ICurrentUser caller, IChatHistoryQuery history, IChatCursor cursors)
  : IRequestHandler<GetMessagesQuery, Result<MessagePage>>
{
  public async Task<Result<MessagePage>> Handle(GetMessagesQuery query, CancellationToken cancellationToken)
  {
    if (!caller.IsAuthenticated || caller.UserId == Guid.Empty)
      return ApiError.From(CommonErrorCode.Unauthorized);
    var actor = new UserId(caller.UserId);
    var authorized = await history.SnapshotAsync(query.ConversationId, actor, cancellationToken);
    if (!authorized.IsSuccess) return authorized.Error!;
    var snapshot = authorized.Value!;
    long? before = null;
    if (query.Before is not null)
    {
      before = cursors.UnprotectOlder(query.Before, actor.Value, snapshot.ConversationId, snapshot.Generation);
      if (before is null || before <= snapshot.JoinedAtSequence || before > snapshot.HighWaterSequence)
        return ApiError.From(CommonErrorCode.ValidationFailed);
    }
    if (query.AfterSequence > snapshot.HighWaterSequence)
      return ApiError.From(CommonErrorCode.ValidationFailed);
    var window = await history.MessagesAsync(snapshot, before, query.AfterSequence, query.Limit + 1, cancellationToken);
    var denied = await history.RecheckAsync(snapshot, actor, cancellationToken);
    if (denied is not null) return denied;
    var hasMore = window.Length > query.Limit;
    var items = window.Take(query.Limit).ToArray();
    string? olderCursor = null;
    if (query.AfterSequence is null)
    {
      Array.Reverse(items);
      if (hasMore)
        olderCursor = cursors.ProtectOlder(actor.Value, snapshot.ConversationId, snapshot.Generation, items[0].Sequence);
    }
    else if (items.Length > 0 && items[0].Sequence > snapshot.JoinedAtSequence + 1)
      olderCursor = cursors.ProtectOlder(actor.Value, snapshot.ConversationId, snapshot.Generation, items[0].Sequence);
    return new MessagePage(items, olderCursor, snapshot.HighWaterSequence, query.AfterSequence is not null && hasMore);
  }
}
