namespace Cozy.Contracts.Features.Chat.ListConversations;

using System.Text.Json.Serialization;
using System.Globalization;

/// <summary>
/// Lists active entitled rooms with saved messages accessible after the membership join boundary.
/// Empty rooms remain usable through StartDirect but are omitted here. Party titles await the persisted party projection.
/// </summary>
public sealed record ListConversationsQuery(
  string? Cursor = null, int Limit = 30, string Section = "established") : IRequest<Result<ConversationPage>>
{
  public const string RouteTemplate = "api/v1/chat/conversations";
  public const string RouteName = "chat.list-conversations";
  [JsonIgnore]
  public string Path => $"{RouteTemplate}?limit={Limit.ToString(CultureInfo.InvariantCulture)}&section={Uri.EscapeDataString(Section)}" +
    (Cursor is null ? "" : $"&cursor={Uri.EscapeDataString(Cursor)}");
}
