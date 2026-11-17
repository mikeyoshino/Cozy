namespace Cozy.Application.Features.Radar.SearchRadar;

using Cozy.Contracts.Features.Radar.SearchRadar;

public sealed class SearchRadarHandler(
  IRepository<Venue> venues,
  IRepository<Gig> gigs,
  IRepository<Artist> artists,
  IRepository<TicketType> ticketTypes)
  : IRequestHandler<SearchRadarQuery, Result<SearchRadarResponse>>
{
  /// <remarks>
  /// Bounding-box prefilter in SQL, exact distance in <see cref="RadarEventFactory"/>. Good enough
  /// for a city-sized dataset; swap to PostGIS ST_DWithin when the PostGIS package is available
  /// (ADR-0003).
  /// </remarks>
  public async Task<Result<SearchRadarResponse>> Handle(
    SearchRadarQuery query,
    CancellationToken cancellationToken)
  {
    var latitudeDelta = query.RadiusKm / 111.0;
    var longitudeDelta = query.RadiusKm / (111.0 * Math.Cos(query.Latitude * Math.PI / 180.0));

    var candidateVenues = await venues.Query()
      .Where(venue => venue.IsActive)
      .Where(venue => venue.Latitude >= query.Latitude - latitudeDelta && venue.Latitude <= query.Latitude + latitudeDelta)
      .Where(venue => venue.Longitude >= query.Longitude - longitudeDelta && venue.Longitude <= query.Longitude + longitudeDelta)
      .OrderBy(venue => venue.Id)
      .Take(query.Take * 4)
      .ToListAsync(cancellationToken);

    var candidateVenueIds = candidateVenues.Select(venue => venue.Id.Value).ToList();
    var today = DateOnly.FromDateTime(DateTime.Today);
    var tomorrow = today.AddDays(1);

    var candidateGigs = await gigs.Query()
      .Where(gig => candidateVenueIds.Contains(gig.VenueId) && !gig.IsCancelled)
      .Where(gig => gig.Date == today || gig.Date == tomorrow)
      .ToListAsync(cancellationToken);

    var lineupArtistIds = candidateGigs
      .SelectMany(gig => gig.ArtistIds)
      .Distinct()
      .Select(artistId => new ArtistId(artistId))
      .ToList();

    var lineup = await artists.ListAsync(artist => lineupArtistIds.Contains(artist.Id), cancellationToken);

    var candidateGigIds = candidateGigs.Select(gig => gig.Id.Value).ToList();
    var tickets = await ticketTypes.ListAsync(
      ticketType => candidateGigIds.Contains(ticketType.GigId),
      cancellationToken);

    var windowStart = DateTime.Today.AddHours(18);
    var windowEnd = DateTime.Today.AddDays(1).AddHours(4);

    var events = RadarEventFactory.Build(
      candidateVenues,
      candidateGigs,
      lineup,
      tickets,
      query.Latitude,
      query.Longitude,
      query.RadiusKm,
      query.GenreIds,
      windowStart,
      windowEnd,
      query.Take);

    return new SearchRadarResponse(events);
  }
}
