namespace Cozy.Application.Features.Chat.Safety;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.Safety;

public interface ISocialSafety
{
  Task<Result<OperationReceipt>> BlockAsync(UserId actor, Guid target, CancellationToken ct);
  Task<Result<ModerationReportDto>> ReportAsync(UserId actor, ReportUserCommand command, CancellationToken ct);
}
