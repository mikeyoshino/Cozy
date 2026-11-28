namespace Cozy.Application.Features.Chat.MarkRead;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.MarkRead;

public sealed class MarkReadHandler(ICurrentUser caller, IChatReceipts receipts)
  : IRequestHandler<MarkReadCommand, Result<ReadReceiptDto>>
{
  public Task<Result<ReadReceiptDto>> Handle(MarkReadCommand command, CancellationToken cancellationToken) =>
    caller.IsAuthenticated && caller.UserId != Guid.Empty
      ? receipts.MarkAsync(command.ConversationId, new UserId(caller.UserId), command.Sequence, cancellationToken)
      : Task.FromResult<Result<ReadReceiptDto>>(ApiError.From(CommonErrorCode.Unauthorized));
}
