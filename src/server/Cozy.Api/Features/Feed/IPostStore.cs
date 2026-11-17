namespace Cozy.Features.Feed;

public interface IPostStore
{
  Task<IReadOnlyList<Post>> RecentAsync(int skip, int take, CancellationToken cancellationToken);

  void Add(Post post);
}
