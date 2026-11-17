namespace Cozy.Features.Feed.GetFeed;

public sealed class GetFeedHandler(IPostStore postStore)
  : IRequestHandler<GetFeedRequest, Result<GetFeedResponse>>
{
  public async Task<Result<GetFeedResponse>> Handle(
    GetFeedRequest query,
    CancellationToken cancellationToken)
  {
    var skip = (query.Page - 1) * query.PageSize;
    var posts = await postStore.RecentAsync(skip, query.PageSize, cancellationToken);

    var dtos = posts
      .Select(post => new FeedPost(
        post.Id.Value,
        post.AuthorUserId,
        post.VenueId,
        post.Text,
        post.MediaUrl,
        post.LikeCount,
        post.CreatedAt))
      .ToList();

    return new GetFeedResponse(query.Page, query.PageSize, dtos);
  }
}
