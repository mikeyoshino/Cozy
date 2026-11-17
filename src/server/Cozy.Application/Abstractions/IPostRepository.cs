namespace Cozy.Application.Abstractions;

public interface IPostRepository
{
  Task<IReadOnlyList<Post>> RecentAsync(int skip, int take, CancellationToken cancellationToken);

  void Add(Post post);
}
