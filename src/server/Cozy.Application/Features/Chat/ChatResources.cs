namespace Cozy.Application.Features.Chat;

internal static class ChatResources
{
  public static string Pair(UserId low, UserId high) => $"direct:{low.Value:N}:{high.Value:N}";
  public static string Route(ConversationRoute route) => route.Kind == Cozy.Domain.Features.Chat.ConversationKind.Direct
    ? Pair(route.DirectLowUserId!.Value, route.DirectHighUserId!.Value)
    : $"party:{route.PartyId:N}";
}
