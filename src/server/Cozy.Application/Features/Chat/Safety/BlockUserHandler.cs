namespace Cozy.Application.Features.Chat.Safety;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.Safety;

public sealed class BlockUserHandler(ICurrentUser caller, ISocialSafety safety) : IRequestHandler<BlockUserCommand, Result<OperationReceipt>>
{
  public Task<Result<OperationReceipt>> Handle(BlockUserCommand command, CancellationToken ct) =>
    caller.IsAuthenticated ? safety.BlockAsync(new UserId(caller.UserId), command.TargetUserId, ct)
      : Task.FromResult<Result<OperationReceipt>>(ApiError.From(CommonErrorCode.Unauthorized));
}
