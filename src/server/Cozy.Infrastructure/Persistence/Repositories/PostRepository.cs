namespace Cozy.Infrastructure.Persistence.Repositories;

public sealed class PostRepository(CozyDbContext dbContext) : IPostRepository
{
  public async Task<IReadOnlyList<Post>> RecentAsync(int skip, int take, CancellationToken cancellationToken) =>
    await dbContext.Posts
      .OrderByDescending(post => post.CreatedAt)
      .Skip(skip)
      .Take(take)
      .ToListAsync(cancellationToken);

  public void Add(Post post) => dbContext.Posts.Add(post);
}
