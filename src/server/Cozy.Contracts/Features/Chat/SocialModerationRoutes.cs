namespace Cozy.Contracts.Features.Chat;

public static class SocialModerationRoutes
{
  public const string List = "api/v1/moderation/social/reports";
  public const string ListName = "chat.moderation.list-reports";
  public const string Decide = List + "/{id:guid}/{operation}";
  public const string DecideName = "chat.moderation.decide-report";
  public const string Evidence = List + "/{id:guid}/evidence";
  public const string EvidenceName = "chat.moderation.get-evidence";
  public const string EvidenceImage = Evidence + "/image";
  public const string EvidenceImageName = "chat.moderation.get-evidence-image";
}
