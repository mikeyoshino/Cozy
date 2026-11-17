namespace Cozy.Application.Abstractions;

public interface IVenueRepository
{
  Task<Venue?> GetAsync(VenueId id, CancellationToken cancellationToken);

  Task<IReadOnlyList<Venue>> ListNearbyAsync(
    double latitude,
    double longitude,
    double radiusKm,
    int limit,
    CancellationToken cancellationToken);

  void Add(Venue venue);
}
