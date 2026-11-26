namespace Cozy.Domain.Features.Feed;

using Cozy.Domain.Common;

public readonly record struct PostId(Guid Value);

public enum PostVisibility
{
  Public = 0,
  Followers = 1,
  Group = 2
}

public enum PostStatus
{
  Published = 0,
  PendingMedia = 1,
  Failed = 2,
  Removed = 3,
  Deleted = 4
}

/// <summary>A feed post written by a user or a venue. Media is referenced, not embedded.</summary>
public sealed class Post : AggregateRoot<PostId>
{
  private Post() : base(default) => Text = null!;

  private Post(PostId id, Guid authorUserId, Guid? venueId, string text) : base(id)
  {
    AuthorUserId = authorUserId;
    VenueId = venueId;
    Text = text;
  }

  public Guid AuthorUserId { get; private set; }

  public Guid? VenueId { get; private set; }

  public string Text { get; private set; }

  public string? MediaUrl { get; private set; }

  public PostVisibility Visibility { get; private set; } = PostVisibility.Public;

  public int LikeCount { get; private set; }

  public PostStatus Status { get; private set; } = PostStatus.Published;

  public DateTimeOffset? PublishedAt { get; private set; }

  public long Version { get; private set; }

  public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

  public static Post Publish(
    Guid authorUserId,
    string text,
    Guid? venueId = null,
    string? mediaUrl = null,
    PostVisibility visibility = PostVisibility.Public)
  {
    if (string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(mediaUrl))
    {
      throw new DomainException("post_empty", "a post needs text or media");
    }

    return new Post(new PostId(Guid.NewGuid()), Guard.NotEmpty(authorUserId, nameof(authorUserId)), venueId, text.Trim())
    {
      MediaUrl = mediaUrl,
      Visibility = visibility,
      PublishedAt = DateTimeOffset.UtcNow
    };
  }

  public static Post RequestPublication(Guid authorUserId, string text, Guid? taggedVenueId,
    bool hasAttachments, bool attachmentsReady, DateTimeOffset now)
  {
    if (text is null || text.Length > 500 ||
        (string.IsNullOrWhiteSpace(text) && taggedVenueId is null && !hasAttachments) ||
        taggedVenueId == Guid.Empty)
    {
      throw new DomainException("post_invalid", "Provide text, photos or a venue; text must not exceed 500 characters.");
    }
    return new Post(new PostId(Guid.NewGuid()), Guard.NotEmpty(authorUserId, nameof(authorUserId)), taggedVenueId, text)
    {
      CreatedAt = now,
      Status = hasAttachments && !attachmentsReady ? PostStatus.PendingMedia : PostStatus.Published,
      PublishedAt = hasAttachments && !attachmentsReady ? null : now
    };
  }

  public bool ReconcileMedia(bool allReady, bool permanentlyFailed, DateTimeOffset now)
  {
    if (Status != PostStatus.PendingMedia || (!allReady && !permanentlyFailed))
    {
      return false;
    }
    Status = permanentlyFailed ? PostStatus.Failed : PostStatus.Published;
    PublishedAt = permanentlyFailed ? null : now;
    Version++;
    return true;
  }

  public void Delete(Guid caller)
  {
    if (caller != AuthorUserId)
    {
      throw new DomainException("post_forbidden", "Only the author can delete this post.");
    }
    Status = PostStatus.Deleted;
    Version++;
  }

  public void RetryPublication()
  {
    if (Status != PostStatus.Failed)
    {
      throw new DomainException("post_conflict", "Only a failed post can be retried.");
    }
    Status = PostStatus.PendingMedia;
    Version++;
  }

  public void Moderate(bool restore)
  {
    if ((restore && Status != PostStatus.Removed) || (!restore && Status != PostStatus.Published))
    {
      throw new DomainException("post_conflict", "Post is not in a moderatable state.");
    }
    Status = restore ? PostStatus.Published : PostStatus.Removed;
    Version++;
  }

  public void Like() => LikeCount++;

  public void Unlike() => LikeCount = Math.Max(0, LikeCount - 1);
}
