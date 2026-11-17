namespace Cozy.Features.Feed;

public sealed class PostStore(CozyDbContext dbContext) : IPostStore
{
  public async Task<IReadOnlyList<Post>> RecentAsync(int skip, int take, CancellationToken cancellationToken) =>
    await dbContext.Posts
      .OrderByDescending(post => post.CreatedAt)
      .Skip(skip)
      .Take(take)
      .ToListAsync(cancellationToken);

  public void Add(Post post) => dbContext.Posts.Add(post);
}
