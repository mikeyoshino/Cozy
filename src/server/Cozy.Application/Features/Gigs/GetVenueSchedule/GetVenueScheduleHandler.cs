namespace Cozy.Application.Features.Gigs.GetVenueSchedule;

using Cozy.Contracts.Features.Gigs.GetVenueSchedule;

public sealed class GetVenueScheduleHandler(IRepository<Venue> venues, IRepository<Gig> gigs, IRepository<Artist> artists)
  : IRequestHandler<GetVenueScheduleQuery, Result<GetVenueScheduleResponse>>
{
  public async Task<Result<GetVenueScheduleResponse>> Handle(
    GetVenueScheduleQuery query,
    CancellationToken cancellationToken)
  {
    var venue = await venues.FindAsync(
      venue => venue.Id == new VenueId(query.VenueId),
      cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var from = query.From ?? today;
    var to = query.To ?? from.AddDays(30);

    var scheduled = await gigs.Query()
      .Where(gig => gig.VenueId == venue.Id.Value && gig.Date >= from && gig.Date <= to && !gig.IsCancelled)
      .OrderBy(gig => gig.Date)
      .ThenBy(gig => gig.StartsAt)
      .ToListAsync(cancellationToken);

    var artistIds = scheduled
      .SelectMany(gig => gig.ArtistIds)
      .Distinct()
      .Select(id => new ArtistId(id))
      .ToList();

    var lineup = await artists.ListAsync(artist => artistIds.Contains(artist.Id), cancellationToken);
    var artistNames = lineup.ToDictionary(artist => artist.Id.Value, artist => artist.Name);

    var schedule = scheduled
      .Select(gig => new ScheduleGig(
        gig.Id.Value,
        gig.Date,
        gig.StartsAt,
        gig.EndsAt,
        gig.EndsNextDay,
        gig.Title,
        gig.ArtistIds
          .Select(artistId => new ScheduleArtist(artistId, artistNames.GetValueOrDefault(artistId, "Unknown artist")))
          .ToList()))
      .ToList();

    return new GetVenueScheduleResponse(venue.Id.Value, venue.Name, schedule);
  }
}
