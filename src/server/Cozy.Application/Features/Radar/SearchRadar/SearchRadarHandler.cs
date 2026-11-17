namespace Cozy.Application.Features.Radar.SearchRadar;

using Cozy.Contracts.Features.Radar.SearchRadar;

public sealed class SearchRadarHandler(IRepository<Venue> venues)
  : IRequestHandler<SearchRadarQuery, Result<SearchRadarResponse>>
{
  /// <remarks>
  /// Bounding-box prefilter in SQL, exact distance in memory. Good enough for a city-sized
  /// dataset; swap to PostGIS ST_DWithin when the PostGIS package is available (ADR-0003).
  /// </remarks>
  public async Task<Result<SearchRadarResponse>> Handle(
    SearchRadarQuery query,
    CancellationToken cancellationToken)
  {
    var latitudeDelta = query.RadiusKm / 111.0;
    var longitudeDelta = query.RadiusKm / (111.0 * Math.Cos(query.Latitude * Math.PI / 180.0));

    var candidates = await venues.Query()
      .Where(venue => venue.IsActive)
      .Where(venue => venue.Latitude >= query.Latitude - latitudeDelta && venue.Latitude <= query.Latitude + latitudeDelta)
      .Where(venue => venue.Longitude >= query.Longitude - longitudeDelta && venue.Longitude <= query.Longitude + longitudeDelta)
      .OrderBy(venue => venue.Id)
      .Take(query.Take * 4)
      .ToListAsync(cancellationToken);

    var genres = query.GenreIds?.ToHashSet() ?? [];

    var pins = candidates
      .Select(venue => (Venue: venue, Distance: DistanceKm(query.Latitude, query.Longitude, venue.Latitude, venue.Longitude)))
      .Where(pair => pair.Distance <= query.RadiusKm)
      .Where(pair => genres.Count == 0 || pair.Venue.GenreIds.Any(genres.Contains))
      .OrderBy(pair => pair.Distance)
      .Take(query.Take)
      .Select(pair => new RadarVenue(
        pair.Venue.Id.Value,
        pair.Venue.Name,
        pair.Venue.AddressLine,
        pair.Venue.Latitude,
        pair.Venue.Longitude,
        pair.Venue.GenreIds))
      .ToList();

    return new SearchRadarResponse(pins);
  }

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
