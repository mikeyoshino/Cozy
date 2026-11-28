namespace Cozy.Contracts.Features.Chat;

public sealed record SocialInvalidation(Guid ConversationId, long HighWaterSequence, long Version, string Kind);

public static class SocialRealtimeEvents
{
  public const string Route = "/hubs/social";
  public const string Changed = "SocialChanged";
}
