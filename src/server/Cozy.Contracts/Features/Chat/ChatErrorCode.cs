namespace Cozy.Contracts.Features.Chat;

public enum ChatErrorCode
{
  [ApiError(404, "Conversation not found.")] ConversationNotFound = 1900,
  [ApiError(409, "Wait for a reply before sending another introduction.")] IntroductionWaiting = 1901,
  [ApiError(422, "Introductions must contain text only.")] IntroductionTextOnly = 1902,
  [ApiError(403, "This conversation is blocked.")] Blocked = 1903,
  [ApiError(409, "This idempotency key conflicts with an existing request.")] IdempotencyConflict = 1904,
  [ApiError(503, "Attachment processing is temporarily unavailable.")] AttachmentUnavailable = 1905,
  [ApiError(422, "The read sequence is invalid.")] ReadSequenceInvalid = 1906
}
