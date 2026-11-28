namespace Cozy.Domain.Features.Chat;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Identity;

public enum ConversationKind { Direct, Party }
public enum DirectConsent { Empty, Waiting, Accepted }

public sealed class Conversation
{
  public Guid Id { get; private set; }
  public ConversationKind Kind { get; private set; }
  public UserId? DirectLowUserId { get; private set; }
  public UserId? DirectHighUserId { get; private set; }
  public Guid? PartyId { get; private set; }
  public DirectConsent Consent { get; private set; }
  public UserId? InitiatorId { get; private set; }
  public long LastSequence { get; private set; }
  public long Version { get; private set; }

  public static Conversation Direct(UserId participantA, UserId participantB)
  {
    var (low, high) = CanonicalPair(participantA, participantB);
    return new() { Id = Guid.NewGuid(), Kind = ConversationKind.Direct, DirectLowUserId = low, DirectHighUserId = high };
  }

  public static Conversation ForParty(Guid partyId, Guid? id = null)
  {
    if (partyId == Guid.Empty || id == Guid.Empty) throw new DomainException("party_invalid", "A party is required.");
    return new() { Id = id ?? Guid.NewGuid(), Kind = ConversationKind.Party, PartyId = partyId, Consent = DirectConsent.Accepted };
  }

  public static (UserId Low, UserId High) CanonicalPair(UserId a, UserId b)
  {
    if (a.Value == Guid.Empty || b.Value == Guid.Empty || a == b)
      throw new DomainException("chat_invalid", "Two distinct participants are required.");
    // UUID byte ordering in PostgreSQL differs from .NET's little-endian Guid byte array.
    return string.CompareOrdinal(a.Value.ToString("N"), b.Value.ToString("N")) < 0 ? (a, b) : (b, a);
  }

  public void ApplyDirectSend(UserId actor, bool hasImage)
  {
    if (Kind != ConversationKind.Direct || (actor != DirectLowUserId && actor != DirectHighUserId))
      throw new DomainException("chat_forbidden", "The participant cannot send to this conversation.");
    if (Consent != DirectConsent.Accepted && hasImage)
      throw new DomainException("chat_intro_text_only", "Introductions must contain text only.");
    if (Consent == DirectConsent.Waiting && actor == InitiatorId)
      throw new DomainException("chat_intro_waiting", "Wait for a reply before sending another introduction.");
    if (Consent == DirectConsent.Empty)
    {
      InitiatorId = actor;
      Consent = DirectConsent.Waiting;
    }
    else if (Consent == DirectConsent.Waiting)
      Consent = DirectConsent.Accepted;
  }

  public long AllocateSequence()
  {
    var sequence = checked(LastSequence + 1);
    var version = checked(Version + 1);
    LastSequence = sequence;
    Version = version;
    return sequence;
  }
}
