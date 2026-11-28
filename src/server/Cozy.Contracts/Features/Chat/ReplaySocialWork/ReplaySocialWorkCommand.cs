namespace Cozy.Contracts.Features.Chat.ReplaySocialWork;

public sealed record ReplaySocialWorkCommand(string Reason) : IRequest<Result<OperationReceipt>>
{
  public const string RouteTemplate = "api/v1/moderation/social/recovery/replay";
  public const string RouteName = "chat.moderation.replay-social-work";
}
