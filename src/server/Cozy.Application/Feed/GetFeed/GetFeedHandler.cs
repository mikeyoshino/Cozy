namespace Cozy.Application.Feed.GetFeed;

public sealed class GetFeedHandler(IPostRepository postRepository)
  : IRequestHandler<GetFeedQuery, Result<GetFeedResponse>>
{
  public async Task<Result<GetFeedResponse>> Handle(
    GetFeedQuery query,
    CancellationToken cancellationToken)
  {
    var skip = (query.Page - 1) * query.PageSize;
    var posts = await postRepository.RecentAsync(skip, query.PageSize, cancellationToken);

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
