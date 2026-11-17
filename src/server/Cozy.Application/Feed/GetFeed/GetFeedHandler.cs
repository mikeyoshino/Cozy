namespace Cozy.Application.Feed.GetFeed;

using Cozy.Contracts.Feed.GetFeed;

public sealed class GetFeedHandler(IAppDbContext db)
  : IRequestHandler<GetFeedQuery, Result<GetFeedResponse>>
{
  public async Task<Result<GetFeedResponse>> Handle(
    GetFeedQuery query,
    CancellationToken cancellationToken)
  {
    var posts = await db.Posts
      .AsNoTracking()
      .OrderByDescending(post => post.CreatedAt)
      .Skip((query.Page - 1) * query.PageSize)
      .Take(query.PageSize)
      .ToListAsync(cancellationToken);

    var items = posts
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
