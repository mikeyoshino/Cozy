namespace Cozy.Features.Radar.SearchRadar;

using Cozy.Features.Venues;

public sealed class SearchRadarHandler(IVenueStore venueStore)
  : IRequestHandler<SearchRadarRequest, Result<SearchRadarResponse>>
{
  public async Task<Result<SearchRadarResponse>> Handle(
    SearchRadarRequest query,
    CancellationToken cancellationToken)
  {
    var venues = await venueStore.ListNearbyAsync(
      query.Latitude,
      query.Longitude,
      query.RadiusKm,
      query.Take * 3,
      cancellationToken);

    var genreFilter = query.GenreIds?.ToHashSet() ?? [];

    var pins = venues
      .Where(venue => genreFilter.Count == 0 || venue.GenreIds.Any(genreFilter.Contains))
      .Take(query.Take)
      .Select(venue => new RadarVenue(
        venue.Id.Value,
        venue.Name,
        venue.AddressLine,
        venue.Latitude,
        venue.Longitude,
        venue.GenreIds))
      .ToList();

    return new SearchRadarResponse(pins);
  }
}
