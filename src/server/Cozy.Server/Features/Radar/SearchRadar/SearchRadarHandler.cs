namespace Cozy.Features.Radar.SearchRadar;

using Cozy.Features.Venues;

public sealed class SearchRadarHandler(IVenueStore venueStore)
  : IRequestHandler<SearchRadar.Query, Result<SearchRadar.Response>>
{
  public async Task<Result<SearchRadar.Response>> Handle(
    SearchRadar.Query query,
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
      .Select(venue => new SearchRadar.VenuePinDto(
        venue.Id.Value,
        venue.Name,
        venue.AddressLine,
        venue.Latitude,
        venue.Longitude,
        venue.GenreIds))
      .ToList();

    return new SearchRadar.Response(pins);
  }
}
