namespace Cozy.Contracts.Features.Chat;

public static class ChatAttachmentRoutes
{
  public const string Create = "api/v1/chat/conversations/{conversationId:guid}/attachments";
  public const string CreateName = "chat.attachments.create";
  public const string Upload = Create + "/{id:guid}/content";
  public const string UploadName = "chat.attachments.upload";
  public const string Complete = Create + "/{id:guid}/complete";
  public const string CompleteName = "chat.attachments.complete";
  public const string Status = Create + "/{id:guid}/status";
  public const string StatusName = "chat.attachments.status";
  public const string Retry = Create + "/{id:guid}/retry";
  public const string RetryName = "chat.attachments.retry";
  public const string Content = Upload;
  public const string ContentName = "chat.attachments.content";
}
