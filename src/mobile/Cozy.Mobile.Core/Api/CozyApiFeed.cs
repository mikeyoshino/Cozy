namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Media;

using System.Text.Json;

using System.Globalization;
using Cozy.Contracts.Features.Feed.V2;

public sealed partial class CozyApi
{
  public Task<ApiResult<CursorPage<PostDetails>>> GetFeedPageAsync(FeedQuery query, CancellationToken cancellationToken = default)
    => QueryFeedAsync("api/v2/feed", query, cancellationToken);

  private Task<ApiResult<CursorPage<PostDetails>>> QueryFeedAsync(string path, FeedQuery query, CancellationToken cancellationToken)
  {
    var values = new Dictionary<string, string?>
    {
      ["cursor"] = query.Cursor,
      ["limit"] = query.Limit.ToString(CultureInfo.InvariantCulture),
      ["mode"] = query.Mode,
      ["q"] = query.Q,
      ["latitude"] = query.Latitude?.ToString(CultureInfo.InvariantCulture),
      ["longitude"] = query.Longitude?.ToString(CultureInfo.InvariantCulture),
      ["radiusKm"] = query.RadiusKm.ToString(CultureInfo.InvariantCulture),
      ["status"] = query.Status,
    };
    var parameters = string.Join("&", values.Where(pair => pair.Value is not null)
      .Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value!)}"));
    return GetAsync<CursorPage<PostDetails>>($"{path}?{parameters}", cancellationToken);
  }

  public Task<ApiResult<PostDetails>> GetFeedPostAsync(Guid id, CancellationToken ct = default) =>
    SendAsync<PostDetails>(HttpMethod.Get, $"api/v2/feed/posts/{id}", null, ct);

  public Task<ApiResult<PostState>> PublishFeedPostAsync(CreateFeedPost input, string key, CancellationToken ct = default) =>
    SendAsync<PostState>(HttpMethod.Post, "api/v2/feed/posts", input, ct, key);

  public Task<ApiResult<PostState>> GetFeedPostStatusAsync(Guid id, CancellationToken ct = default) =>
    SendAsync<PostState>(HttpMethod.Get, $"api/v2/feed/posts/{id}/status", null, ct);

  public Task<ApiResult<PostState>> RetryFeedPostAsync(Guid id, VersionInput input, CancellationToken ct = default) =>
    SendAsync<PostState>(HttpMethod.Post, $"api/v2/feed/posts/{id}/retry", input, ct);

  public Task<ApiResult<bool>> DeleteFeedPostAsync(Guid id, long version, CancellationToken ct = default) =>
    SendAsync<bool>(HttpMethod.Delete, $"api/v2/feed/posts/{id}?expectedVersion={version}", null, ct);

  public Task<ApiResult<CursorPage<PublicProfile>>> FindFeedPeopleAsync(string? query, string? cursor, CancellationToken ct = default) =>
    SendAsync<CursorPage<PublicProfile>>(HttpMethod.Get, $"api/v2/feed/people?limit=20{FeedCursor(cursor)}&q={Uri.EscapeDataString(query ?? string.Empty)}", null, ct);

  public Task<ApiResult<CursorPage<VenueSummary>>> FindFeedVenuesAsync(string? query, string? cursor, CancellationToken ct = default) =>
    SendAsync<CursorPage<VenueSummary>>(HttpMethod.Get, $"api/v2/feed/venues?limit=20{FeedCursor(cursor)}&q={Uri.EscapeDataString(query ?? string.Empty)}", null, ct);

  public Task<ApiResult<CursorPage<PublicProfile>>> GetFeedLikesAsync(Guid id, string? cursor, CancellationToken ct = default) =>
    SendAsync<CursorPage<PublicProfile>>(HttpMethod.Get, $"api/v2/feed/posts/{id}/likes?limit=20{FeedCursor(cursor)}", null, ct);

  public Task<ApiResult<CursorPage<CommentDetails>>> GetFeedCommentsAsync(Guid id, string? cursor, CancellationToken ct = default) =>
    SendAsync<CursorPage<CommentDetails>>(HttpMethod.Get, $"api/v2/feed/posts/{id}/comments?limit=20{FeedCursor(cursor)}", null, ct);

  public Task<ApiResult<CursorPage<CommentDetails>>> GetFeedRepliesAsync(Guid id, string? cursor, CancellationToken ct = default) =>
    SendAsync<CursorPage<CommentDetails>>(HttpMethod.Get, $"api/v2/feed/comments/{id}/replies?limit=20{FeedCursor(cursor)}", null, ct);

  public Task<ApiResult<CursorPage<PostDetails>>> GetFeedProfilePostsAsync(Guid id, string? cursor, CancellationToken ct = default) =>
    SendAsync<CursorPage<PostDetails>>(HttpMethod.Get, $"api/v2/feed/people/{id}/posts?limit=20{FeedCursor(cursor)}", null, ct);

  public Task<ApiResult<CursorPage<PostDetails>>> GetSavedFeedPostsAsync(FeedQuery query, CancellationToken ct = default) =>
    QueryFeedAsync("api/v2/me/feed/saved", query, ct);

  public Task<ApiResult<PublicProfile>> GetFeedProfileAsync(Guid id, CancellationToken ct = default) =>
    SendAsync<PublicProfile>(HttpMethod.Get, $"api/v2/feed/people/{id}", null, ct);

  public Task<ApiResult<PublicProfile>> GetOwnFeedProfileAsync(CancellationToken ct = default) =>
    SendAsync<PublicProfile>(HttpMethod.Get, "api/v2/feed/people/me", null, ct);

  public Task<ApiResult<ReactionState>> SetFeedLikeAsync(Guid id, bool enabled, CancellationToken ct = default) =>
    SendAsync<ReactionState>(enabled ? HttpMethod.Put : HttpMethod.Delete, $"api/v2/feed/posts/{id}/likes/me", null, ct);

  public Task<ApiResult<ReactionState>> SetFeedCommentLikeAsync(Guid id, bool enabled, CancellationToken ct = default) =>
    SendAsync<ReactionState>(enabled ? HttpMethod.Put : HttpMethod.Delete, $"api/v2/feed/comments/{id}/likes/me", null, ct);

  public Task<ApiResult<bool>> SetFeedSaveAsync(Guid id, bool enabled, CancellationToken ct = default) =>
    SendAsync<bool>(enabled ? HttpMethod.Put : HttpMethod.Delete, $"api/v2/feed/posts/{id}/saved/me", null, ct);

  public Task<ApiResult<RelationshipState>> SetFeedFollowAsync(Guid id, bool enabled, CancellationToken ct = default) =>
    SendAsync<RelationshipState>(enabled ? HttpMethod.Put : HttpMethod.Delete, $"api/v2/feed/people/{id}/followers/me", null, ct);

  public Task<ApiResult<bool>> HideFeedPostAsync(Guid id, CancellationToken ct = default) =>
    SendAsync<bool>(HttpMethod.Put, $"api/v2/feed/posts/{id}/hidden/me", null, ct);

  public Task<ApiResult<bool>> MuteFeedProfileAsync(Guid id, CancellationToken ct = default) =>
    SendAsync<bool>(HttpMethod.Put, $"api/v2/feed/people/{id}/muted/me", null, ct);

  public Task<ApiResult<JsonElement>> ReportFeedPostAsync(Guid id, ReportInput input, string key, CancellationToken ct = default) =>
    SendAsync<JsonElement>(HttpMethod.Post, $"api/v2/feed/posts/{id}/reports", input, ct, key);

  public Task<ApiResult<CommentDetails>> AddFeedCommentAsync(Guid id, CreateFeedComment input, string key, CancellationToken ct = default) =>
    SendAsync<CommentDetails>(HttpMethod.Post, $"api/v2/feed/posts/{id}/comments", input, ct, key);

  public Task<ApiResult<NotificationPage>> GetFeedNotificationsAsync(string? cursor, CancellationToken ct = default) =>
    SendAsync<NotificationPage>(HttpMethod.Get, $"api/v2/me/feed/notifications?limit=20{FeedCursor(cursor)}", null, ct);

  public Task<ApiResult<JsonElement>> ReadFeedNotificationAsync(Guid id, CancellationToken ct = default) =>
    SendAsync<JsonElement>(HttpMethod.Put, $"api/v2/me/feed/notifications/{id}/read", null, ct);

  public Task<ApiResult<JsonElement>> ReadAllFeedNotificationsAsync(ReadAllInput input, CancellationToken ct = default) =>
    SendAsync<JsonElement>(HttpMethod.Post, "api/v2/me/feed/notifications/read-all", input, ct);

  private static string FeedCursor(string? cursor) => cursor is null ? string.Empty : "&cursor=" + Uri.EscapeDataString(cursor);
}
