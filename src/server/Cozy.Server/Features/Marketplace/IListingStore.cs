namespace Cozy.Features.Marketplace;

public interface IListingStore
{
  Task<Listing?> GetAsync(ListingId id, CancellationToken cancellationToken);

  Task<IReadOnlyList<Listing>> ActiveAsync(int take, CancellationToken cancellationToken);

  void Add(Listing listing);
}
