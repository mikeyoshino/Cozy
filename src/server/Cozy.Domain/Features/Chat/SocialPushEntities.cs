namespace Cozy.Domain.Features.Chat;

using Cozy.Domain.Features.Identity;

public sealed class SocialPushDevice
{
  public Guid InstallationId { get; set; }
  public UserId UserId { get; set; }
  public string SecretHash { get; set; } = "";
  public long Revision { get; set; }
  public string Platform { get; set; } = "";
  public string Token { get; set; } = "";
  public string TokenHash { get; set; } = "";
  public bool PermissionGranted { get; set; }
}
public sealed class SocialPushJob
{
  public Guid ConversationId { get; set; }
  public UserId UserId { get; set; }
  public long Sequence { get; set; }
  public long? LeasedSequence { get; set; }
  public Guid? LeaseId { get; set; }
  public DateTimeOffset? LeaseUntil { get; set; }
  public DateTimeOffset NextAttemptAt { get; set; }
  public int Attempts { get; set; }
  public string? LastOutcome { get; set; }
  public string? TerminalCode { get; set; }
}
