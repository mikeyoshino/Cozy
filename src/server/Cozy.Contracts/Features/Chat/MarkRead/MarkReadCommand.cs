namespace Cozy.Contracts.Features.Chat.MarkRead;

public sealed record MarkReadCommand(Guid ConversationId, long Sequence) : IRequest<Result<ReadReceiptDto>>
{
  public const string RouteTemplate = "api/v1/chat/conversations/{conversationId:guid}/read";
  public const string RouteName = "chat.mark-read";
}

public sealed class MarkReadValidator : AbstractValidator<MarkReadCommand>
{
  public MarkReadValidator()
  {
    RuleFor(x => x.ConversationId).NotEmpty();
    RuleFor(x => x.Sequence).GreaterThan(0);
  }
}
