namespace Cozy.Application.Gigs.GetVenueSchedule;

using Cozy.Contracts.Gigs.GetVenueSchedule;

public sealed class GetVenueScheduleHandler(IAppDbContext db)
  : IRequestHandler<GetVenueScheduleQuery, Result<GetVenueScheduleResponse>>
{
  public async Task<Result<GetVenueScheduleResponse>> Handle(
    GetVenueScheduleQuery query,
    CancellationToken cancellationToken)
  {
    var venue = await db.Venues
      .AsNoTracking()
      .FirstOrDefaultAsync(venue => venue.Id == new VenueId(query.VenueId), cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var from = query.From ?? today;
    var to = query.To ?? from.AddDays(30);

    var gigs = await db.Gigs
      .AsNoTracking()
      .Where(gig => gig.VenueId == venue.Id.Value && gig.Date >= from && gig.Date <= to && !gig.IsCancelled)
      .OrderBy(gig => gig.Date)
      .ThenBy(gig => gig.StartsAt)
      .ToListAsync(cancellationToken);

    var artistIds = gigs
      .SelectMany(gig => gig.ArtistIds)
      .Distinct()
      .Select(id => new ArtistId(id))
      .ToList();

    var artists = await db.Artists
      .AsNoTracking()
      .Where(artist => artistIds.Contains(artist.Id))
      .ToListAsync(cancellationToken);

    var artistNames = artists.ToDictionary(artist => artist.Id.Value, artist => artist.Name);

    var schedule = gigs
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
