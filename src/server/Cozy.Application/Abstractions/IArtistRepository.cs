namespace Cozy.Application.Abstractions;

public interface IArtistRepository
{
  Task<Artist?> GetAsync(ArtistId id, CancellationToken cancellationToken);

  Task<IReadOnlyList<Artist>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

  void Add(Artist artist);
}
