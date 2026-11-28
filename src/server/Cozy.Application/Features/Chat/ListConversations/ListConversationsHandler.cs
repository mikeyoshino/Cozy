namespace Cozy.Application.Features.Chat.ListConversations;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.ListConversations;

public sealed class ListConversationsHandler(ICurrentUser caller, IChatHistoryQuery history, IChatCursor cursors)
  : IRequestHandler<ListConversationsQuery, Result<ConversationPage>>
{
  public async Task<Result<ConversationPage>> Handle(ListConversationsQuery query, CancellationToken cancellationToken)
  {
    if (!caller.IsAuthenticated || caller.UserId == Guid.Empty)
      return ApiError.From(CommonErrorCode.Unauthorized);
    var actor = new UserId(caller.UserId);
    ConversationListKey? boundary = null;
    if (query.Cursor is not null)
    {
      boundary = cursors.UnprotectList(query.Cursor, actor.Value, query.Section);
      if (boundary is null) return ApiError.From(CommonErrorCode.ValidationFailed);
    }
    var candidates = await history.ListAsync(actor, query.Section, boundary, query.Limit + 1, cancellationToken);
    var page = candidates.Take(query.Limit).ToArray();
    var visible = await history.RefilterAsync(actor, query.Section, page, cancellationToken);
    // Continue from the scanned boundary even if concurrent revocation hides every row.
    var next = candidates.Length > query.Limit
      ? cursors.ProtectList(actor.Value, query.Section, page[^1].Key)
      : null;
    return new ConversationPage(visible, next);
  }
}
