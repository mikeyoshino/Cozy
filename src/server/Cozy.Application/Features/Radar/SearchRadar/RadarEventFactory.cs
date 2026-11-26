namespace Cozy.Application.Features.Radar.SearchRadar;

using Cozy.Contracts.Features.Radar.SearchRadar;

public sealed record RadarPerformances(IReadOnlyList<RadarEvent> Events,
  IReadOnlyDictionary<Guid, RadarFeaturedArtist> FeaturedArtists, DateTimeOffset? NextArtistChangeAtUtc);

/// <summary>
/// Projects the evening event list and each venue's current or upcoming artist at the search instant.
/// </summary>
public static class RadarEventFactory
{
  private const string Currency = "THB";

  public static RadarPerformances Build(
    IReadOnlyCollection<RadarVenueMatch> venues,
    IReadOnlyCollection<Gig> gigs,
    IReadOnlyCollection<Artist> artists,
    IReadOnlyCollection<TicketType> ticketTypes,
    IReadOnlyCollection<Guid>? genreIds,
    DateTimeOffset now)
  {
    var venuesById = venues.ToDictionary(match => match.Venue.Id.Value);
    var zones = venues.Select(match => match.Venue.TimeZoneId).Distinct().ToDictionary(zone => zone,
      zone => (Night: PerformanceTime.ServiceDate(now, zone), Today: PerformanceTime.CalendarDate(now, zone)));
    var artistsById = artists.ToDictionary(artist => artist.Id.Value);
    var cheapestTicketByGigId = ticketTypes
      .GroupBy(ticketType => ticketType.GigId)
      .ToDictionary(group => group.Key, group => group.Min(ticketType => ticketType.Price));
    var genreFilter = genreIds is { Count: > 0 } ? genreIds.ToHashSet() : null;

    var events = new List<RadarEvent>();
    var featured = new Dictionary<Guid, RadarFeaturedArtist>();

    // The earliest still-running set wins at a multi-stage venue, followed by the next set today.
    foreach (var gig in gigs.OrderBy(g => g.StartsAtUtc).ThenBy(g => g.Id.Value))
    {
      if (gig.Status != GigStatus.Published || gig.EndsAtUtc <= now || !venuesById.TryGetValue(gig.VenueId, out var match))
      {
        continue;
      }

      var venue = match.Venue;
      var (night, today) = zones[venue.TimeZoneId];
      var startsAt = gig.CalendarStartDate.ToDateTime(gig.StartsAt);

      // The first loaded artist in lineup order headlines.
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

      // Use the performance's genres when set, otherwise use the combined lineup genres.
      var eventGenreIds = (gig.GenreIds.Count > 0 ? gig.GenreIds : lineup.SelectMany(artist => artist.GenreIds))
        .Distinct()
        .Order()
        .ToArray();

      if (genreFilter is not null && eventGenreIds.All(genreId => !genreFilter.Contains(genreId)))
      {
        continue;
      }

      if (gig.StartsAtUtc <= now || gig.CalendarStartDate == today)
      {
        featured.TryAdd(gig.VenueId, new RadarFeaturedArtist(headline.Id.Value, headline.Name, headline.ImageUrl,
          gig.StartsAtUtc, gig.EndsAtUtc));
      }

      // The evening event list retains its service-night window independently of all-day map pins.
      if (startsAt < night.ToDateTime(new TimeOnly(18, 0)) || startsAt >= night.AddDays(1).ToDateTime(new TimeOnly(4, 0)))
      {
        continue;
      }

      decimal? priceFrom = cheapestTicketByGigId.TryGetValue(gig.Id.Value, out var price) ? price : null;

      events.Add(new RadarEvent(
        gig.Id.Value,
        headline.Id.Value,
        headline.Name,
        gig.ImageUrl ?? headline.ImageUrl,
        venue.Id.Value,
        venue.Name,
        venue.Area,
        venue.Latitude,
        venue.Longitude,
        startsAt,
        priceFrom,
        Currency,
        match.DistanceKm,
        eventGenreIds,
        string.IsNullOrEmpty(gig.Title) ? headline.Name : gig.Title, gig.StageName, gig.CustomerMessage));
    }

    var nextChange = zones.Select(entry => NextMidnight(entry.Value.Today, entry.Key))
      .Concat(featured.Values.Select(a => a.StartsAtUtc > now ? a.StartsAtUtc : a.EndsAtUtc))
      .Select(instant => (DateTimeOffset?)instant).Min();
    return new RadarPerformances(events, featured, nextChange);
  }

  private static DateTimeOffset NextMidnight(DateOnly today, string zoneId)
  {
    var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
    var local = today.AddDays(1).ToDateTime(TimeOnly.MinValue);
    // Some zones change offset at midnight. Select the first existing instant of the new date.
    while (zone.IsInvalidTime(local))
    {
      local = local.AddMinutes(1);
    }

    return zone.IsAmbiguousTime(local)
      ? new DateTimeOffset(local, zone.GetAmbiguousTimeOffsets(local).Max()).ToUniversalTime()
      : TimeZoneInfo.ConvertTimeToUtc(local, zone);
  }
}
