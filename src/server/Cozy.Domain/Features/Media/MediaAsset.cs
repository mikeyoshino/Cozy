namespace Cozy.Domain.Features.Media;

using Cozy.Domain.Common;

public enum MediaStatus
{
  Pending,
  Uploaded,
  Processing,
  Ready,
  Failed,
  Expired,
  Deleted
}

public enum MediaPurpose { Feed, PublicProfile, PrivateChat }

public sealed class MediaAsset
{
  public const long MaximumBytes = 6 * 1024 * 1024;
  public const long MaximumPrivateBytes = 10 * 1024 * 1024;
  public MediaPurpose Purpose { get; private set; }
  public Guid? PrivateConversationId { get; private set; }
  public Guid? ChatMessageId { get; private set; }
  public Guid Id { get; private set; }
  public Guid OwnerId { get; private set; }
  public string Provider { get; private set; } = "Local";
  public string ContentType { get; private set; } = string.Empty;
  public long ExpectedBytes { get; private set; }
  public string? Checksum { get; private set; }
  public MediaStatus Status { get; private set; }
  public DateTimeOffset CreatedAt { get; private set; }
  public DateTimeOffset ExpiresAt { get; private set; }
  public DateTimeOffset? LeaseUntil { get; private set; }
  public Guid? LeaseId { get; private set; }
  public Guid? PostId { get; private set; }
  public string? ErrorCode { get; private set; }
  public int Attempts { get; private set; }
  public long Version { get; private set; }
  public DateTimeOffset? PurgedAt { get; private set; }

  public static MediaAsset Create(Guid ownerId, string contentType, long bytes, DateTimeOffset now,
    MediaPurpose purpose = MediaPurpose.Feed, Guid? conversationId = null)
  {
    if (ownerId == Guid.Empty || bytes <= 0 || bytes > (purpose == MediaPurpose.PrivateChat ? MaximumPrivateBytes : MaximumBytes) ||
        !Enum.IsDefined(purpose) || (purpose == MediaPurpose.PrivateChat ? conversationId is null || conversationId == Guid.Empty : conversationId is not null) ||
        contentType is not ("image/jpeg" or "image/png" or "image/webp"))
    {
      throw new DomainException("media_invalid", "Unsupported image type or size.");
    }

    return new MediaAsset
    {
      Id = Guid.NewGuid(), OwnerId = ownerId, ContentType = contentType,
      ExpectedBytes = bytes, CreatedAt = now, ExpiresAt = now.AddHours(24), Purpose = purpose, PrivateConversationId = conversationId
    };
  }

  public bool Complete(long actualBytes, string checksum, DateTimeOffset now)
  {
    if (Status != MediaStatus.Pending)
    {
      if (actualBytes == ExpectedBytes && string.Equals(Checksum, checksum, StringComparison.OrdinalIgnoreCase) &&
          Status is MediaStatus.Uploaded or MediaStatus.Processing or MediaStatus.Ready)
      {
        return false;
      }
      throw new DomainException("media_conflict", "This upload can no longer be completed.");
    }
    if (now >= ExpiresAt || actualBytes != ExpectedBytes || checksum.Length != 64 ||
        checksum.Any(c => !char.IsAsciiHexDigit(c)))
    {
      throw new DomainException("media_invalid", "Upload is expired or incomplete.");
    }
    Checksum = checksum.ToLowerInvariant();
    Status = MediaStatus.Uploaded;
    Version++;
    return true;
  }

  public void Attach(Guid ownerId, Guid postId, DateTimeOffset now)
  {
    if (Purpose != MediaPurpose.Feed || OwnerId != ownerId || postId == Guid.Empty || (PostId.HasValue && PostId != postId) ||
        (PostId is null && now >= ExpiresAt) || Status is MediaStatus.Deleted or MediaStatus.Expired or MediaStatus.Failed)
    {
      throw new DomainException("media_unavailable", "Media cannot be attached to this post.");
    }
    PostId = postId;
    Version++;
  }

  public void BindChat(Guid owner, Guid room, Guid message)
  {
    if (Purpose != MediaPurpose.PrivateChat || PrivateConversationId != room || OwnerId != owner ||
        Status != MediaStatus.Ready || message == Guid.Empty || (ChatMessageId is not null && ChatMessageId != message))
      throw new DomainException("chat_attachment_unavailable", "The image cannot be bound.");
    ChatMessageId = message;
    Version++;
  }

  public Guid? Claim(DateTimeOffset now)
  {
    if (Status != MediaStatus.Uploaded && !(Status == MediaStatus.Processing && LeaseUntil <= now))
    {
      return null;
    }
    Status = MediaStatus.Processing;
    LeaseId = Guid.NewGuid();
    LeaseUntil = now.AddMinutes(5);
    Attempts++;
    Version++;
    return LeaseId;
  }

  public bool Finish(Guid leaseId, string? errorCode)
  {
    if (Status != MediaStatus.Processing || LeaseId != leaseId)
    {
      return false;
    }
    Status = errorCode is null ? MediaStatus.Ready : MediaStatus.Failed;
    ErrorCode = errorCode;
    LeaseUntil = null;
    LeaseId = null;
    Version++;
    return true;
  }

  public void Delete()
  {
    Status = MediaStatus.Deleted;
    LeaseId = null;
    LeaseUntil = null;
    Version++;
  }

  public void Retry(long expectedVersion)
  {
    if (Version != expectedVersion || Status != MediaStatus.Failed || ErrorCode != "media_processing_unavailable")
    {
      throw new DomainException("media_conflict", "Only transient failed processing can be retried at the current version.");
    }
    Status = MediaStatus.Uploaded;
    ErrorCode = null;
    Version++;
  }

  public void MarkPurged(DateTimeOffset now)
  {
    if (Status != MediaStatus.Deleted)
    {
      throw new DomainException("media_conflict", "Only deleted media can be purged.");
    }
    PurgedAt = now;
    Version++;
  }
}
