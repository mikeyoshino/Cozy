namespace Cozy.Contracts.Features.Chat.StartDirect;

public sealed record StartDirectCommand(Guid RecipientId) : IRequest<Result<ConversationDto>>
{
  public const string RouteTemplate = "api/v1/chat/direct";
  public const string RouteName = "chat.start-direct";
  public string Path => RouteTemplate;
}
