namespace Cozy.Contracts.Features.Chat.Safety;

public sealed record ReportUserCommand(Guid TargetUserId, Guid? ConversationId, Guid? MessageId, string ReasonCode, string Details)
  : IRequest<Result<ModerationReportDto>>
{
  public const string RouteTemplate = "api/v1/chat/reports";
  public const string RouteName = "chat.report-user";
}

public sealed class ReportUserValidator : AbstractValidator<ReportUserCommand>
{
  public ReportUserValidator()
  {
    RuleFor(x => x.TargetUserId).NotEmpty();
    RuleFor(x => x.ReasonCode).Must(x => x is "harassment" or "spam" or "unsafe" or "other");
    RuleFor(x => x.Details).NotNull().MaximumLength(1000);
    RuleFor(x => x).Must(x => x.MessageId is null || x.ConversationId is not null);
  }
}
