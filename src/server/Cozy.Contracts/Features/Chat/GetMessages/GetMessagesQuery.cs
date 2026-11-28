namespace Cozy.Contracts.Features.Chat.GetMessages;

using System.Text.Json.Serialization;
using System.Globalization;

/// <summary>
/// Returns chronological messages within the authorized high-water snapshot, without changing read receipts.
/// Before pages backwards; AfterSequence catches up forwards. Omitting both bootstraps the latest accessible window.
/// </summary>
public sealed record GetMessagesQuery(
  Guid ConversationId, string? Before = null, long? AfterSequence = null, int Limit = 50) : IRequest<Result<MessagePage>>
{
  public const string RouteTemplate = "api/v1/chat/conversations/{conversationId:guid}/messages";
  public const string RouteName = "chat.get-messages";
  [JsonIgnore]
  public string Path => $"api/v1/chat/conversations/{ConversationId:D}/messages?limit={Limit.ToString(CultureInfo.InvariantCulture)}" +
    (Before is null ? "" : $"&before={Uri.EscapeDataString(Before)}") +
    (AfterSequence is null ? "" : $"&afterSequence={AfterSequence.Value.ToString(CultureInfo.InvariantCulture)}");
}
