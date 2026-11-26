namespace Cozy.Application.Features.Feed.GetFeed;

using Cozy.Contracts.Features.Feed.GetFeed;
public sealed class GetFeedHandler(IRepository<Post> posts)
  : IRequestHandler<GetFeedQuery, Result<GetFeedResponse>>
{
  public async Task<Result<GetFeedResponse>> Handle(
    GetFeedQuery query,
    CancellationToken cancellationToken)
  {
    var page = await posts.Query()
      .Where(post => post.Status == PostStatus.Published && post.Visibility == PostVisibility.Public)
      .OrderByDescending(post => post.CreatedAt)
      .Skip((query.Page - 1) * query.PageSize)
      .Take(query.PageSize)
      .ToListAsync(cancellationToken);

    var items = page
      .Select(post => new FeedPost(
        post.Id.Value,
        post.AuthorUserId,
        post.VenueId,
        post.Text,
        post.MediaUrl,
        post.LikeCount,
        post.CreatedAt))
      .ToList();

    return new GetFeedResponse(query.Page, query.PageSize, items);
  }
}
