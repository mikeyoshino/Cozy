namespace Cozy.Application.Features.Chat.GetReceipts;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.GetReceipts;

public sealed class GetReceiptsHandler(ICurrentUser caller, IChatHistoryQuery history, IChatReceipts receipts, IChatCursor cursor)
  : IRequestHandler<GetReceiptsQuery, Result<ReceiptPage>>
{
  public async Task<Result<ReceiptPage>> Handle(GetReceiptsQuery query, CancellationToken cancellationToken)
  {
    if (!caller.IsAuthenticated || caller.UserId == Guid.Empty) return ApiError.From(CommonErrorCode.Unauthorized);
    var actor = new UserId(caller.UserId);
    var result = await history.SnapshotAsync(query.ConversationId, actor, cancellationToken);
    if (!result.IsSuccess) return result.Error!;
    var snapshot = result.Value!;
    if (query.Sequence <= snapshot.JoinedAtSequence || query.Sequence > snapshot.HighWaterSequence ||
        !await receipts.ExistsAsync(query.ConversationId, query.Sequence, cancellationToken))
      return ApiError.From(ChatErrorCode.ReadSequenceInvalid);
    var after = query.Cursor is null ? null : cursor.UnprotectReceipt(query.Cursor, caller.UserId, query.ConversationId, snapshot.Generation, query.Sequence);
    if (query.Cursor is not null && after is null) return ApiError.From(CommonErrorCode.ValidationFailed);
    var rows = await receipts.GetAsync(query.ConversationId, query.Sequence, after, query.Limit + 1, cancellationToken);
    var denied = await history.RecheckAsync(snapshot, actor, cancellationToken);
    if (denied is not null) return denied;
    var page = rows.Members.Take(query.Limit).ToArray();
    var next = rows.Members.Length > query.Limit
      ? cursor.ProtectReceipt(caller.UserId, query.ConversationId, snapshot.Generation, query.Sequence, page[^1].UserId) : null;
    return new ReceiptPage(rows.EligibleCount, rows.ReadCount, page, next);
  }
}
