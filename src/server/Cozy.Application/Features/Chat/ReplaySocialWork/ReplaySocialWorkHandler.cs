namespace Cozy.Application.Features.Chat.ReplaySocialWork;

using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.ReplaySocialWork;

public sealed class ReplaySocialWorkHandler(ICurrentUser caller, ISocialRecovery recovery, ReplaySocialWorkValidator validator)
  : IRequestHandler<ReplaySocialWorkCommand, Result<OperationReceipt>>
{
  public async Task<Result<OperationReceipt>> Handle(ReplaySocialWorkCommand command, CancellationToken ct)
  {
    if (!caller.IsAuthenticated) return ApiError.From(CommonErrorCode.Unauthorized);
    var actor = new UserId(caller.UserId);
    if (!await recovery.IsAdministratorAsync(actor, ct))
      throw new FeedException("Platform administrator permission required.", 403);
    if (!(await validator.ValidateAsync(command, ct)).IsValid)
      throw new FeedException("A recovery reason is required.", 400);
    await recovery.ReplayAsync(actor, command.Reason.Trim(), ct);
    return new OperationReceipt(true);
  }
}
