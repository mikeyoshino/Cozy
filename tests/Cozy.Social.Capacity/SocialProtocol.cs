namespace Cozy.Social.Capacity;

using Cozy.Contracts.Features.Chat;

public static class SocialProtocol
{
  public static bool MessageInvalidation(SocialInvalidation change, Guid room) =>
    change.ConversationId == room && change.Kind == "MessageSaved";
}
