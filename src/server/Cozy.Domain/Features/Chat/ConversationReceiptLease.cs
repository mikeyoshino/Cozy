namespace Cozy.Domain.Features.Chat;

public sealed class ConversationReceiptLease
{
  public Guid ConversationId { get; private set; }
  public Guid? LeaseId { get; private set; }
  public DateTimeOffset? LeaseUntil { get; private set; }
  public DateTimeOffset NextAllowedAt { get; private set; }
  public Cozy.Domain.Features.Identity.UserId? RecipientCursor { get; private set; }
}
