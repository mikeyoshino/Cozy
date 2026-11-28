namespace Cozy.Domain.Features.Chat;

using System.Text;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Identity;

public sealed class ChatMessage
{
  public Guid Id { get; private set; }
  public Guid ConversationId { get; private set; }
  public UserId SenderId { get; private set; }
  public Guid ClientMessageId { get; private set; }
  public long Sequence { get; private set; }
  public DateTimeOffset SavedAt { get; private set; }
  public string? Text { get; private set; }
  public Guid? AttachmentId { get; private set; }
  public string PayloadHash { get; private set; } = "";
  public bool Hidden { get; private set; }
  public void Hide() => Hidden = true;

  public static ChatMessage Saved(Guid conversationId, UserId senderId, Guid clientMessageId, long sequence,
    DateTimeOffset savedAt, string? text, Guid? attachmentId, string payloadHash)
  {
    if (conversationId == Guid.Empty || senderId.Value == Guid.Empty || clientMessageId == Guid.Empty || sequence <= 0 ||
        (string.IsNullOrWhiteSpace(text) && attachmentId is null) || attachmentId == Guid.Empty ||
        (text is not null && text.EnumerateRunes().Count() > 4000) ||
        payloadHash.Length != 64 || payloadHash.Any(c => !char.IsAsciiHexDigit(c)))
      throw new DomainException("chat_invalid", "The message input is invalid.");
    return new()
    {
      Id = Guid.NewGuid(), ConversationId = conversationId, SenderId = senderId, ClientMessageId = clientMessageId,
      Sequence = sequence, SavedAt = TimestampPrecision.TruncateToMicroseconds(savedAt.ToUniversalTime()),
      Text = text, AttachmentId = attachmentId, PayloadHash = payloadHash
    };
  }
}
