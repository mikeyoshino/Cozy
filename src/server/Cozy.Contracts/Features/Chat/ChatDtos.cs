namespace Cozy.Contracts.Features.Chat;

public sealed record MessageDto(
  Guid Id,
  Guid ConversationId,
  Guid SenderId,
  Guid ClientMessageId,
  long Sequence,
  DateTimeOffset SavedAt,
  string? Text,
  Guid? AttachmentId,
  string? SenderDisplayName = null);

public sealed record MessagePage(
  MessageDto[] Items,
  string? OlderCursor,
  long HighWaterSequence,
  bool HasMoreAfter);

public sealed record ConversationDto(
  Guid Id,
  string Kind,
  string State,
  string Title,
  long LastSequence,
  long OwnReadSequence,
  long Version,
  DateTimeOffset? LastMessageAt = null,
  string? LastMessagePreview = null,
  bool LastMessageHasAttachment = false,
  bool LastMessageIsOwn = false,
  long UnreadCount = 0,
  Guid? OtherUserId = null,
  Guid? AvatarMediaId = null);

public sealed record ConversationPage(ConversationDto[] Items, string? NextCursor);

public sealed record ReadReceiptDto(Guid ConversationId, long Sequence);

public sealed record ReceiptMemberDto(Guid UserId, long ReadSequence, string DisplayName = "");

public sealed record ReceiptPage(
  long EligibleCount,
  long ReadCount,
  ReceiptMemberDto[] Items,
  string? NextCursor);

public sealed record AttachmentUploadDto(
  Guid Id,
  string UploadPath,
  DateTimeOffset ExpiresAt,
  long MaximumBytes);

public sealed record AttachmentStatusDto(
  Guid Id,
  string State,
  string? ErrorCode,
  bool Retryable,
  long Version);

public sealed record AttachmentContentPermit(
  Guid AttachmentId,
  string ContentType,
  string Variant,
  long Version);

public sealed record ModerationReportDto(
  Guid Id,
  Guid ReporterId,
  Guid TargetUserId,
  Guid? ConversationId,
  Guid? MessageId,
  string ReasonCode,
  string Details,
  string State,
  Guid? AssignedAdminId,
  long Version,
  DateTimeOffset CreatedAt);

public sealed record ModerationPage(ModerationReportDto[] Items, string? NextCursor);

public sealed record OperationReceipt(bool Applied);
