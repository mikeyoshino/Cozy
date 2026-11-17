namespace Cozy.Application.Features.Radar.SearchRadar;

using Cozy.Contracts.Features.Radar.SearchRadar;

/// <summary>
/// Pure, in-memory projection of loaded radar data into the event list. It never hits the database
/// and never reads the clock: the caller passes the "tonight" window, so the same inputs always
/// produce the same events.
/// </summary>
public static class RadarEventFactory
{
  private const string Currency = "THB";
  private const double EarthRadiusKm = 6371.0;

  public static IReadOnlyList<RadarEvent> Build(
    IReadOnlyCollection<Venue> venues,
    IReadOnlyCollection<Gig> gigs,
    IReadOnlyCollection<Artist> artists,
    IReadOnlyCollection<TicketType> ticketTypes,
    double latitude,
    double longitude,
    double radiusKm,
    IReadOnlyCollection<Guid>? genreIds,
    DateTime windowStart,
    DateTime windowEnd,
    int take)
  {
    var venuesById = venues.ToDictionary(venue => venue.Id.Value);
    var artistsById = artists.ToDictionary(artist => artist.Id.Value);
    var cheapestTicketByGigId = ticketTypes
      .GroupBy(ticketType => ticketType.GigId)
      .ToDictionary(group => group.Key, group => group.Min(ticketType => ticketType.Price));
    var genreFilter = genreIds is { Count: > 0 } ? genreIds.ToHashSet() : null;

    var events = new List<RadarEvent>();

    foreach (var gig in gigs)
    {
      // Rule 1: a gig without its venue in the loaded set cannot be placed on the radar.
      if (!venuesById.TryGetValue(gig.VenueId, out var venue))
      {
        continue;
      }

      // Rule 2: the gig start is the local date + local start time, half-open window [start, end).
      var startsAt = gig.Date.ToDateTime(gig.StartsAt);
      if (startsAt < windowStart || startsAt >= windowEnd)
      {
        continue;
      }

      // Rule 3: lineup in ArtistIds order; the first loaded artist headlines. No artist -> skip.
      var lineup = new List<Artist>(gig.ArtistIds.Count);
      foreach (var artistId in gig.ArtistIds)
      {
        if (artistsById.TryGetValue(artistId, out var artist))
        {
          lineup.Add(artist);
        }
      }

      if (lineup.Count == 0)
      {
        continue;
      }

      var headline = lineup[0];

      // Rule 4: the union of every lineup artist's genres, deduplicated and ordered ascending.
      var eventGenreIds = lineup
        .SelectMany(artist => artist.GenreIds)
        .Distinct()
        .Order()
        .ToArray();

      // Rule 5: an explicit filter keeps only gigs whose lineup shares at least one genre.
      if (genreFilter is not null && eventGenreIds.All(genreId => !genreFilter.Contains(genreId)))
      {
        continue;
      }

      // Rule 6: rounded Haversine distance; anything beyond the radius is dropped.
      var distanceKm = Round(DistanceKm(latitude, longitude, venue.Latitude, venue.Longitude));
      if (distanceKm > radiusKm)
      {
        continue;
      }

      // Rule 7: cheapest ticket of this gig, or null when it is free, always priced in THB.
      decimal? priceFrom = cheapestTicketByGigId.TryGetValue(gig.Id.Value, out var price) ? price : null;

      events.Add(new RadarEvent(
        gig.Id.Value,
        headline.Id.Value,
        headline.Name,
        headline.ImageUrl,
        venue.Id.Value,
        venue.Name,
        venue.Area,
        venue.Latitude,
        venue.Longitude,
        startsAt,
        priceFrom,
        Currency,
        distanceKm,
        eventGenreIds));
    }

    // Rule 8: nearest first, then earliest start, then event id; finally the caller's page size.
    return events
      .OrderBy(radarEvent => radarEvent.DistanceKm)
      .ThenBy(radarEvent => radarEvent.StartsAt)
      .ThenBy(radarEvent => radarEvent.Id)
      .Take(take)
      .ToList();
  }

  private static double Round(double distanceKm) =>
    Math.Round(distanceKm, 1, MidpointRounding.AwayFromZero);

  private static double DistanceKm(double latitude1, double longitude1, double latitude2, double longitude2)
  {
    var latitudeDelta = ToRadians(latitude2 - latitude1);
    var longitudeDelta = ToRadians(longitude2 - longitude1);
    var a = (Math.Sin(latitudeDelta / 2) * Math.Sin(latitudeDelta / 2))
            + (Math.Cos(ToRadians(latitude1)) * Math.Cos(ToRadians(latitude2))
               * Math.Sin(longitudeDelta / 2) * Math.Sin(longitudeDelta / 2));

    return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
  }

  private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;
}
