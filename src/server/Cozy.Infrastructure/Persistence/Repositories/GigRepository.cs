namespace Cozy.Infrastructure.Persistence.Repositories;

public sealed class GigRepository(CozyDbContext dbContext) : IGigRepository
{
  public Task<Gig?> GetAsync(GigId id, CancellationToken cancellationToken) =>
    dbContext.Gigs.FirstOrDefaultAsync(gig => gig.Id == id, cancellationToken);

  public async Task<IReadOnlyList<Gig>> ForVenueAsync(
    Guid venueId,
    DateOnly from,
    DateOnly to,
    CancellationToken cancellationToken) =>
    await dbContext.Gigs
      .Where(gig => gig.VenueId == venueId && gig.Date >= from && gig.Date <= to && !gig.IsCancelled)
      .OrderBy(gig => gig.Date)
      .ThenBy(gig => gig.StartsAt)
      .ToListAsync(cancellationToken);

  public void Add(Gig gig) => dbContext.Gigs.Add(gig);
}
