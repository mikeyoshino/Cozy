namespace Cozy.Infrastructure.Persistence.Repositories;

public sealed class ListingRepository(CozyDbContext dbContext) : IListingRepository
{
  public Task<Listing?> GetAsync(ListingId id, CancellationToken cancellationToken) =>
    dbContext.Listings.FirstOrDefaultAsync(listing => listing.Id == id, cancellationToken);

  public async Task<IReadOnlyList<Listing>> ActiveAsync(int take, CancellationToken cancellationToken) =>
    await dbContext.Listings
      .Where(listing => listing.Status == ListingStatus.Active)
      .OrderByDescending(listing => listing.CreatedAt)
      .Take(take)
      .ToListAsync(cancellationToken);

  public void Add(Listing listing) => dbContext.Listings.Add(listing);
}
