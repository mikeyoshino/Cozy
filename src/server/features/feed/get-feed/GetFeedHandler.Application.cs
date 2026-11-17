namespace Cozy.Features.Feed.GetFeed;

public sealed class GetFeedHandler(IPostStore postStore)
  : IRequestHandler<GetFeed.Query, Result<GetFeed.Response>>
{
  public async Task<Result<GetFeed.Response>> Handle(
    GetFeed.Query query,
    CancellationToken cancellationToken)
  {
    var skip = (query.Page - 1) * query.PageSize;
    var posts = await postStore.RecentAsync(skip, query.PageSize, cancellationToken);

    var dtos = posts
      .Select(post => new GetFeed.PostDto(
        post.Id.Value,
        post.AuthorUserId,
        post.VenueId,
        post.Text,
        post.MediaUrl,
        post.LikeCount,
        post.CreatedAt))
      .ToList();

    return new GetFeed.Response(query.Page, query.PageSize, dtos);
  }
}
