namespace Cozy.Application.Features.Radar.SearchRadar;

using Cozy.Contracts.Features.Radar.SearchRadar;

public sealed class SearchRadarHandler(
  IRepository<Venue> venues,
  IRepository<Gig> gigs,
  IRepository<Artist> artists,
  IRepository<TicketType> ticketTypes,
  IPublicOffers offers,
  TimeProvider clock)
  : IRequestHandler<SearchRadarQuery, Result<SearchRadarResponse>>
{
  public async Task<Result<SearchRadarResponse>> Handle(
    SearchRadarQuery query,
    CancellationToken cancellationToken)
  {
    var matches = await RadarVenueSearch.WithinRadius(venues.Query().AsNoTracking(), query).ToListAsync(cancellationToken);
    if (matches.Count == 0)
    {
      return new SearchRadarResponse([], [], []);
    }

    var candidateVenueIds = matches.Select(match => match.Venue.Id.Value).ToList();
    var now = clock.GetUtcNow();
    var earliest = now.AddDays(-2);
    var latest = now.AddDays(2);

    var candidateGigs = await gigs.Query()
      .Where(gig => candidateVenueIds.Contains(gig.VenueId) && gig.Status == GigStatus.Published)
      .Where(gig => gig.StartsAtUtc >= earliest && gig.StartsAtUtc < latest && gig.EndsAtUtc > now)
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

    var events = RadarEventFactory.Build(matches, candidateGigs, lineup, tickets, query.GenreIds, now);
    var publicOffers = await offers.ForVenuesAsync(candidateVenueIds, cancellationToken);
    return RadarVenueSearch.Results(matches, events, publicOffers, query);
  }
}
