namespace Cozy.Infrastructure.Persistence.Repositories;

public sealed class VenueRepository(CozyDbContext dbContext) : IVenueRepository
{
  public Task<Venue?> GetAsync(VenueId id, CancellationToken cancellationToken) =>
    dbContext.Venues.FirstOrDefaultAsync(venue => venue.Id == id, cancellationToken);

  /// <remarks>
  /// Bounding-box prefilter in SQL, exact distance in memory. Good enough for a city-sized dataset;
  /// swap to PostGIS <c>ST_DWithin</c> when the PostGIS package is available (see ADR-0003).
  /// </remarks>
  public async Task<IReadOnlyList<Venue>> ListNearbyAsync(
    double latitude,
    double longitude,
    double radiusKm,
    int limit,
    CancellationToken cancellationToken)
  {
    var latitudeDelta = radiusKm / 111.0;
    var longitudeDelta = radiusKm / (111.0 * Math.Cos(latitude * Math.PI / 180.0));

    var candidates = await dbContext.Venues
      .Where(venue => venue.IsActive)
      .Where(venue => venue.Latitude >= latitude - latitudeDelta && venue.Latitude <= latitude + latitudeDelta)
      .Where(venue => venue.Longitude >= longitude - longitudeDelta && venue.Longitude <= longitude + longitudeDelta)
      .OrderBy(venue => venue.Id)
      .Take(limit * 4)
      .ToListAsync(cancellationToken);

    return candidates
      .Select(venue => (Venue: venue, Distance: DistanceKm(latitude, longitude, venue.Latitude, venue.Longitude)))
      .Where(pair => pair.Distance <= radiusKm)
      .OrderBy(pair => pair.Distance)
      .Take(limit)
      .Select(pair => pair.Venue)
      .ToList();
  }

  public void Add(Venue venue) => dbContext.Venues.Add(venue);

  private static double DistanceKm(double latitude1, double longitude1, double latitude2, double longitude2)
  {
    const double earthRadiusKm = 6371.0;
    var latitudeDelta = ToRadians(latitude2 - latitude1);
    var longitudeDelta = ToRadians(longitude2 - longitude1);
    var a = Math.Sin(latitudeDelta / 2) * Math.Sin(latitudeDelta / 2)
            + Math.Cos(ToRadians(latitude1)) * Math.Cos(ToRadians(latitude2))
            * Math.Sin(longitudeDelta / 2) * Math.Sin(longitudeDelta / 2);
    return earthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
  }

  private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;
}
