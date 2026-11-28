namespace Cozy.Domain.Features.Chat;

using Cozy.Domain.Features.Identity;

public sealed class SocialReport
{
  public Guid Id { get; private set; }
  public UserId ReporterId { get; private set; }
  public UserId TargetUserId { get; private set; }
  public Guid? ConversationId { get; private set; }
  public Guid? MessageId { get; private set; }
  public string ReasonCode { get; private set; } = "";
  public string Details { get; private set; } = "";
  public string State { get; private set; } = "Open";
  public UserId? AssignedAdminId { get; private set; }
  public long Version { get; private set; }
  public DateTimeOffset CreatedAt { get; private set; }
  public static SocialReport Create(UserId reporter, UserId target, Guid? room, Guid? message, string reason, string details, DateTimeOffset now) =>
    new() { Id = Guid.NewGuid(), ReporterId = reporter, TargetUserId = target, ConversationId = room, MessageId = message,
      ReasonCode = reason, Details = details.Trim(), CreatedAt = now.ToUniversalTime() };
  public void Claim(UserId admin) { AssignedAdminId = admin; State = "Claimed"; Version = checked(Version + 1); }
  public void Resolve() { State = "Resolved"; Version = checked(Version + 1); }
}
