namespace Cozy.Features.Artists;

public sealed class ArtistStore(CozyDbContext dbContext) : IArtistStore
{
  public Task<Artist?> GetAsync(ArtistId id, CancellationToken cancellationToken) =>
    dbContext.Artists.FirstOrDefaultAsync(artist => artist.Id == id, cancellationToken);

  public async Task<IReadOnlyList<Artist>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
    await dbContext.Artists
      .Where(artist => ids.Contains(artist.Id.Value))
      .ToListAsync(cancellationToken);

  public void Add(Artist artist) => dbContext.Artists.Add(artist);
}
