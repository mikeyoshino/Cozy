namespace Cozy.Contracts.Features.Chat.SendMessage;

using System.Text.Json.Serialization;

public sealed record SendMessageCommand(
  Guid ConversationId, Guid ClientMessageId, string? Text, Guid? AttachmentId) : IRequest<Result<MessageDto>>
{
  public const string RouteTemplate = "api/v1/chat/conversations/{conversationId:guid}/messages";
  public const string RouteName = "chat.send-message";
  [JsonIgnore]
  public string Path => $"api/v1/chat/conversations/{ConversationId}/messages";
}
