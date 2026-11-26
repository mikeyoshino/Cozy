namespace Cozy.Domain.Features.Feed;

public sealed class PostMedia
{
  public Guid PostId { get; set; }
  public Guid MediaId { get; set; }
  public int SortOrder { get; set; }
}

public sealed class FeedRelationship
{
  public Guid ActorId { get; set; }
  public Guid TargetId { get; set; }
  public string Kind { get; set; } = "";
  public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class FeedComment
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid PostId { get; set; }
  public Guid AuthorId { get; set; }
  public Guid? RootId { get; set; }
  public string Text { get; set; } = "";
  public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
  public DateTimeOffset? DeletedAt { get; set; }
  public long Version { get; set; }
}

public sealed class FeedMention
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid? PostId { get; set; }
  public Guid? CommentId { get; set; }
  public Guid UserId { get; set; }
  public int Start { get; set; }
  public int Length { get; set; }
}

public sealed class FeedNotification
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid RecipientId { get; set; }
  public Guid ActorId { get; set; }
  public string Kind { get; set; } = "";
  public Guid? PostId { get; set; }
  public Guid? CommentId { get; set; }
  public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
  public DateTimeOffset? ReadAt { get; set; }
  public string SourceEventId { get; set; } = "";
}

public sealed class ContentReport
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid ReporterId { get; set; }
  public Guid PostId { get; set; }
  public string Reason { get; set; } = "";
  public string Status { get; set; } = "Open";
  public Guid? ReviewerId { get; set; }
  public string? Resolution { get; set; }
  public long Version { get; set; }
  public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ModerationAudit
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid ActorId { get; set; }
  public Guid TargetId { get; set; }
  public string Permission { get; set; } = "";
  public string Before { get; set; } = "";
  public string After { get; set; } = "";
  public string Reason { get; set; } = "";
  public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class FeedIdempotency
{
  public Guid ActorId { get; set; }
  public string Operation { get; set; } = "";
  public string Key { get; set; } = "";
  public string RequestHash { get; set; } = "";
  public string Result { get; set; } = "";
}

