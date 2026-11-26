namespace Cozy.Application.Features.Radar.SearchRadar;

using Cozy.Contracts.Features.Promotions;
using Cozy.Contracts.Features.Radar.SearchRadar;

public sealed record RadarVenueMatch(Venue Venue, double DistanceKm);

public static class RadarVenueSearch
{
  private const double EarthRadiusKm = 6371;
  private const double RadiansPerDegree = Math.PI / 180;

  public static IQueryable<RadarVenueMatch> WithinRadius(IQueryable<Venue> venues, SearchRadarQuery query)
  {
    // This conservative latitude band uses the active/location index. The Haversine longitude
    // term is periodic, so a search crossing the date line or enclosing a pole needs no special case.
    var latitudeDelta = query.RadiusKm / 111;
    var minimumLatitude = query.Latitude - latitudeDelta;
    var maximumLatitude = query.Latitude + latitudeDelta;
    var centerCosine = Math.Cos(query.Latitude * RadiansPerDegree);
    var radiusSine = Math.Sin(query.RadiusKm / (2 * EarthRadiusKm));
    var maxHaversine = radiusSine * radiusSine;

    return from venue in venues
           where venue.IsActive && venue.Latitude >= minimumLatitude && venue.Latitude <= maximumLatitude
           let latitudeSine = Math.Sin((venue.Latitude - query.Latitude) * RadiansPerDegree / 2)
           let longitudeSine = Math.Sin((venue.Longitude - query.Longitude) * RadiansPerDegree / 2)
           let haversine = latitudeSine * latitudeSine
             + centerCosine * Math.Cos(venue.Latitude * RadiansPerDegree) * longitudeSine * longitudeSine
           where haversine <= maxHaversine
           select new RadarVenueMatch(venue, 2 * EarthRadiusKm * Math.Asin(Math.Sqrt(haversine)));
  }

  public static SearchRadarResponse Results(IReadOnlyCollection<RadarVenueMatch> matches,
    RadarPerformances performances, IReadOnlyCollection<PublicOffer> offers, SearchRadarQuery query)
  {
    var ordered = matches.OrderBy(match => match.DistanceKm).ThenBy(match => match.Venue.Id.Value).ToList();
    var genres = query.GenreIds is { Count: > 0 } ? query.GenreIds.ToHashSet() : null;
    var eventVenueIds = performances.Events.Select(e => e.VenueId).Concat(performances.FeaturedArtists.Keys).ToHashSet();
    var nearby = ordered
      .Where(match => genres == null || genres.Overlaps(match.Venue.GenreIds) || eventVenueIds.Contains(match.Venue.Id.Value))
      .Select(match => new RadarVenue(match.Venue.Id.Value, match.Venue.Name, match.Venue.Latitude,
        match.Venue.Longitude, match.DistanceKm, match.Venue.AddressLine, match.Venue.Area,
        performances.FeaturedArtists.GetValueOrDefault(match.Venue.Id.Value), match.Venue.TimeZoneId))
      .ToList();

    var offersByVenue = offers.ToLookup(offer => offer.VenueId);
    var offerVenues = ordered.Where(match => offersByVenue.Contains(match.Venue.Id.Value))
      .Take(query.Take)
      .Select(match => new RadarOfferVenue(match.Venue.Id.Value, match.Venue.Name, match.Venue.Latitude,
        match.Venue.Longitude, Round(match.DistanceKm), offersByVenue[match.Venue.Id.Value].ToList()))
      .ToList();

    var eventPage = performances.Events.OrderBy(e => e.DistanceKm).ThenBy(e => e.StartsAt).ThenBy(e => e.Id)
      .Take(query.Take).Select(e => e with { DistanceKm = Round(e.DistanceKm) }).ToList();
    return new SearchRadarResponse(eventPage, offerVenues, nearby, performances.NextArtistChangeAtUtc);
  }

  private static double Round(double distanceKm) => Math.Round(distanceKm, 1, MidpointRounding.AwayFromZero);
}
