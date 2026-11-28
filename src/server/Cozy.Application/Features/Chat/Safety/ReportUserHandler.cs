namespace Cozy.Application.Features.Chat.Safety;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.Safety;

public sealed class ReportUserHandler(ICurrentUser caller, ISocialSafety safety) : IRequestHandler<ReportUserCommand, Result<ModerationReportDto>>
{
  public Task<Result<ModerationReportDto>> Handle(ReportUserCommand command, CancellationToken ct) =>
    caller.IsAuthenticated ? safety.ReportAsync(new UserId(caller.UserId), command, ct)
      : Task.FromResult<Result<ModerationReportDto>>(ApiError.From(CommonErrorCode.Unauthorized));
}
