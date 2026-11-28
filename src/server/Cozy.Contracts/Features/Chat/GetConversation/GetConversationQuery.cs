namespace Cozy.Contracts.Features.Chat.GetConversation;

public sealed record GetConversationQuery(Guid ConversationId) : IRequest<Result<ConversationDto>>
{
  public const string RouteTemplate = "api/v1/chat/conversations/{conversationId:guid}";
  public const string RouteName = "chat.get-conversation";
}
public sealed class GetConversationValidator : AbstractValidator<GetConversationQuery>
{
  public GetConversationValidator() => RuleFor(x => x.ConversationId).NotEmpty();
}
