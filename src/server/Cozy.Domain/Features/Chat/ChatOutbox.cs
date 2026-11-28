namespace Cozy.Domain.Features.Chat;

using System.Diagnostics;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Identity;

public enum ChatOutboxKind { MessageSaved, ReceiptsChanged, AccessRevoked, ContentHidden }

public sealed class ChatOutbox
{
  public Guid Id { get; private set; }
  public Guid ConversationId { get; private set; }
  public Guid? MessageId { get; private set; }
  public UserId? TargetUserId { get; private set; }
  public UserId? ReadActorId { get; private set; }
  public long Sequence { get; private set; }
  public ChatOutboxKind Kind { get; private set; }
  public string? TraceParent { get; private set; }
  public DateTimeOffset CreatedAt { get; private set; }
  public DateTimeOffset NextAttemptAt { get; private set; }
  public Guid? LeaseId { get; private set; }
  public DateTimeOffset? LeaseUntil { get; private set; }
  public UserId? RecipientCursor { get; private set; }
  public int Attempts { get; private set; }
  public DateTimeOffset? PublishedAt { get; private set; }
  public string? TerminalCode { get; private set; }

  public static ChatOutbox MessageSaved(ChatMessage message, string? traceParent) =>
    Create(message.ConversationId, ChatOutboxKind.MessageSaved, message.Sequence, message.SavedAt, traceParent,
      messageId: message.Id);

  public static ChatOutbox ReceiptsChanged(Guid room, UserId readActor, long sequence, DateTimeOffset now, string? traceParent) =>
    Create(room, ChatOutboxKind.ReceiptsChanged, sequence, now, traceParent, readActorId: readActor);

  public static ChatOutbox AccessRevoked(Guid room, UserId target, long sequence, DateTimeOffset now, string? traceParent) =>
    Create(room, ChatOutboxKind.AccessRevoked, sequence, now, traceParent, targetUserId: target);
  public static ChatOutbox ContentHidden(ChatMessage message, DateTimeOffset now, string? traceParent) =>
    Create(message.ConversationId, ChatOutboxKind.ContentHidden, message.Sequence, now, traceParent, messageId: message.Id);

  private static ChatOutbox Create(Guid room, ChatOutboxKind kind, long sequence, DateTimeOffset now, string? traceParent,
    Guid? messageId = null, UserId? readActorId = null, UserId? targetUserId = null)
  {
    if (room == Guid.Empty || sequence < 0 || readActorId?.Value == Guid.Empty || targetUserId?.Value == Guid.Empty ||
        (traceParent is not null && (traceParent.Length != 55 || !traceParent.StartsWith("00-", StringComparison.Ordinal) ||
          !ActivityContext.TryParse(traceParent, null, out var context) || context.TraceId == default || context.SpanId == default)))
      throw new DomainException("chat_invalid", "The outbox metadata is invalid.");
    return new()
    {
      Id = Guid.NewGuid(), ConversationId = room, Kind = kind, Sequence = sequence, MessageId = messageId,
      ReadActorId = readActorId, TargetUserId = targetUserId, TraceParent = traceParent,
      CreatedAt = now.ToUniversalTime(), NextAttemptAt = now.ToUniversalTime()
    };
  }
}
