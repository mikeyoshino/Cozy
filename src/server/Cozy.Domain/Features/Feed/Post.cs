namespace Cozy.Domain.Features.Feed;

using Cozy.Domain.Common;

public readonly record struct PostId(Guid Value);

public enum PostVisibility
{
  Public = 0,
  Followers = 1,
  Group = 2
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
      Visibility = visibility
    };
  }

  public void Like() => LikeCount++;

  public void Unlike() => LikeCount = Math.Max(0, LikeCount - 1);
}
