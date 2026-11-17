namespace Cozy.Features.Artists;

public sealed class ArtistStore(CozyDbContext dbContext) : IArtistStore
{
  public Task<Artist?> GetAsync(ArtistId id, CancellationToken cancellationToken) =>
    dbContext.Artists.FirstOrDefaultAsync(artist => artist.Id == id, cancellationToken);

  public async Task<IReadOnlyList<Artist>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
  {
    // Compare typed ids, not a converted property's .Value — EF cannot translate that inside a query.
    var artistIds = ids.Select(id => new ArtistId(id)).ToList();

    return await dbContext.Artists
      .Where(artist => artistIds.Contains(artist.Id))
      .ToListAsync(cancellationToken);
  }

  public void Add(Artist artist) => dbContext.Artists.Add(artist);
}
