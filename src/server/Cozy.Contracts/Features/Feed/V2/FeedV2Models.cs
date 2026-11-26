namespace Cozy.Contracts.Features.Feed.V2;

public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor, bool HasMore);
public sealed record FeedQuery(string? Cursor = null, int Limit = 20, string Mode = "all", string? Q = null, double? Latitude = null, double? Longitude = null, double RadiusKm = 25, string? Status = null);
public sealed record MentionInput(Guid UserId, int Start, int Length);
public sealed record CreateFeedPost(string Text, Guid? VenueId, Guid[] MediaIds, MentionInput[] Mentions);
public sealed record CreateFeedComment(string Text, Guid? RootId, MentionInput[] Mentions);
public sealed record PublicProfile(Guid Id, string DisplayName, string Handle, string? AvatarUrl, string? Bio, bool Following, int FollowerCount)
{
  public static PublicProfile From(Guid id, string displayName, bool following, int followerCount) =>
    new(id, displayName, "u" + id.ToString("N"), null, null, following, followerCount);
}
public sealed record VenueSummary(Guid Id, string Name, string? Area, double Latitude, double Longitude);
public sealed record FeedMedia(Guid Id, int SortOrder, IReadOnlyList<FeedVariant> Variants);
public sealed record FeedVariant(string Type, string Url, int Width, int Height)
{
  public static FeedVariant From(Guid mediaId, string type, int version, int width, int height) =>
    new(type, $"/api/v2/media/{mediaId}/{type}?version={version}", width, height);
}
public sealed record PostDetails(Guid Id, long Version, PublicProfile Author, string Text, IReadOnlyList<MentionInput> Mentions, VenueSummary? Venue, IReadOnlyList<FeedMedia> Media, DateTimeOffset? PublishedAt, int LikeCount, int CommentCount, bool Liked, bool Saved, string[] AllowedActions, string Status, IReadOnlyList<PublicProfile>? LikePreview = null, CommentDetails? CommentPreview = null)
{
  public static PostDetails From(PostProjection source, PublicProfile author,
    IReadOnlyList<MentionInput> mentions, VenueSummary? venue, IReadOnlyList<FeedMedia> media,
    int reactionCount, int commentCount, bool liked, bool saved, Guid viewerId) =>
    new(source.Id, source.Version, author, source.Text, mentions, venue, media, source.PublishedAt,
      source.HistoricalLikeCount + reactionCount, commentCount, liked, saved,
      source.AuthorUserId == viewerId ? ["delete", "save"] : ["report", "hide", "mute", "save"], source.Status);
}

public sealed record PostProjection(Guid Id, long Version, Guid AuthorUserId, string Text,
  DateTimeOffset? PublishedAt, int HistoricalLikeCount, string Status);
public sealed record PostState(Guid PostId, string Status, long Version, Guid[] FailedMediaIds, bool Retryable);
public sealed record CommentDetails(Guid Id, Guid PostId, Guid? RootId, PublicProfile Author, string Text, IReadOnlyList<MentionInput> Mentions, DateTimeOffset CreatedAt, int LikeCount, int ReplyCount, bool Liked);
public sealed record ReactionState(int LikeCount, bool Liked);
public sealed record RelationshipState(bool Following, int FollowerCount);
public sealed record ReportInput(string Reason);
public sealed record VersionInput(long ExpectedVersion);
public sealed record ModerationInput(string Reason, long ExpectedVersion, string? Decision = null, Guid? ReviewerId = null);
public sealed record ReadAllInput(DateTimeOffset Through);
public sealed record NotificationDetails(Guid Id, PublicProfile Actor, string Kind, Guid? PostId, Guid? CommentId, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, bool Available);
public sealed record NotificationPage(IReadOnlyList<NotificationDetails> Items, string? NextCursor, bool HasMore, int UnreadCount, DateTimeOffset Cutoff);
