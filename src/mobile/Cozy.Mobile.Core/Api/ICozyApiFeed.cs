namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Media;

using System.Text.Json;

using Cozy.Contracts.Features.Feed.V2;

public partial interface ICozyApi
{
  Task<ApiResult<CursorPage<PostDetails>>> GetFeedPageAsync(FeedQuery query, CancellationToken cancellationToken = default);

  Task<ApiResult<PostDetails>> GetFeedPostAsync(Guid id, CancellationToken ct = default);

  Task<ApiResult<PostState>> PublishFeedPostAsync(CreateFeedPost input, string key, CancellationToken ct = default);

  Task<ApiResult<PostState>> GetFeedPostStatusAsync(Guid id, CancellationToken ct = default);

  Task<ApiResult<PostState>> RetryFeedPostAsync(Guid id, VersionInput input, CancellationToken ct = default);

  Task<ApiResult<bool>> DeleteFeedPostAsync(Guid id, long version, CancellationToken ct = default);

  Task<ApiResult<CursorPage<PublicProfile>>> FindFeedPeopleAsync(string? query, string? cursor, CancellationToken ct = default);

  Task<ApiResult<CursorPage<VenueSummary>>> FindFeedVenuesAsync(string? query, string? cursor, CancellationToken ct = default);

  Task<ApiResult<CursorPage<PublicProfile>>> GetFeedLikesAsync(Guid id, string? cursor, CancellationToken ct = default);

  Task<ApiResult<CursorPage<CommentDetails>>> GetFeedCommentsAsync(Guid id, string? cursor, CancellationToken ct = default);

  Task<ApiResult<CursorPage<CommentDetails>>> GetFeedRepliesAsync(Guid id, string? cursor, CancellationToken ct = default);

  Task<ApiResult<CursorPage<PostDetails>>> GetFeedProfilePostsAsync(Guid id, string? cursor, CancellationToken ct = default);

  Task<ApiResult<CursorPage<PostDetails>>> GetSavedFeedPostsAsync(FeedQuery query, CancellationToken ct = default);

  Task<ApiResult<PublicProfile>> GetFeedProfileAsync(Guid id, CancellationToken ct = default);

  Task<ApiResult<PublicProfile>> GetOwnFeedProfileAsync(CancellationToken ct = default);

  Task<ApiResult<ReactionState>> SetFeedLikeAsync(Guid id, bool enabled, CancellationToken ct = default);

  Task<ApiResult<ReactionState>> SetFeedCommentLikeAsync(Guid id, bool enabled, CancellationToken ct = default);

  Task<ApiResult<bool>> SetFeedSaveAsync(Guid id, bool enabled, CancellationToken ct = default);

  Task<ApiResult<RelationshipState>> SetFeedFollowAsync(Guid id, bool enabled, CancellationToken ct = default);

  Task<ApiResult<bool>> HideFeedPostAsync(Guid id, CancellationToken ct = default);

  Task<ApiResult<bool>> MuteFeedProfileAsync(Guid id, CancellationToken ct = default);

  Task<ApiResult<JsonElement>> ReportFeedPostAsync(Guid id, ReportInput input, string key, CancellationToken ct = default);

  Task<ApiResult<CommentDetails>> AddFeedCommentAsync(Guid id, CreateFeedComment input, string key, CancellationToken ct = default);

  Task<ApiResult<NotificationPage>> GetFeedNotificationsAsync(string? cursor, CancellationToken ct = default);

  Task<ApiResult<JsonElement>> ReadFeedNotificationAsync(Guid id, CancellationToken ct = default);

  Task<ApiResult<JsonElement>> ReadAllFeedNotificationsAsync(ReadAllInput input, CancellationToken ct = default);
}
