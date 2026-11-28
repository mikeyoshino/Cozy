namespace Cozy.Domain.Features.Chat;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Identity;

public sealed class ConversationMember
{
  public Guid ConversationId { get; private set; }
  public UserId UserId { get; private set; }
  public long ReadSequence { get; private set; }
  public long JoinedAtSequence { get; private set; }
  public bool Active { get; private set; }
  public long Generation { get; private set; }

  public static ConversationMember Join(Guid conversationId, UserId userId, long joinedAtSequence)
  {
    if (conversationId == Guid.Empty || userId.Value == Guid.Empty || joinedAtSequence < 0)
      throw new DomainException("chat_invalid", "The membership input is invalid.");
    return new()
    {
      ConversationId = conversationId, UserId = userId, Active = true, Generation = 1,
      JoinedAtSequence = joinedAtSequence, ReadSequence = joinedAtSequence
    };
  }

  public void Revoke()
  {
    if (!Active) return;
    Generation = checked(Generation + 1);
    Active = false;
  }

  public bool MarkRead(long sequence)
  {
    if (!Active || sequence <= JoinedAtSequence)
      throw new DomainException("chat_invalid", "The visible read sequence is invalid.");
    if (sequence <= ReadSequence) return false;
    ReadSequence = sequence;
    return true;
  }

  public void Reactivate(long joinedAtSequence)
  {
    if (Active || joinedAtSequence < JoinedAtSequence)
      throw new DomainException("chat_invalid", "The membership cannot be reactivated at this sequence.");
    Generation = checked(Generation + 1);
    JoinedAtSequence = ReadSequence = joinedAtSequence;
    Active = true;
  }
}
