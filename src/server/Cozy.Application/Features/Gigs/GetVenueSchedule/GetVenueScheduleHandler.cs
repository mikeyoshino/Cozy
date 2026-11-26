namespace Cozy.Application.Features.Gigs.GetVenueSchedule;

using Cozy.Contracts.Features.Gigs.GetVenueSchedule;

public sealed class GetVenueScheduleHandler(IRepository<Venue> venues, IRepository<Gig> gigs, IRepository<Artist> artists,
  IPublicOffers offers, TimeProvider clock)
  : IRequestHandler<GetVenueScheduleQuery, Result<GetVenueScheduleResponse>>
{
  public async Task<Result<GetVenueScheduleResponse>> Handle(
    GetVenueScheduleQuery query,
    CancellationToken cancellationToken)
  {
    var venue = await venues.FindAsync(
      venue => venue.Id == new VenueId(query.VenueId),
      cancellationToken);

    if (venue is null || !venue.IsActive)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    var now = clock.GetUtcNow();
    var today = PerformanceTime.ServiceDate(now, venue.TimeZoneId);
    var from = query.From ?? today;
    var to = query.To ?? from.AddDays(30);

    var scheduled = await gigs.Query()
      .Where(gig => gig.VenueId == venue.Id.Value && gig.Date >= from && gig.Date <= to
        && (gig.Status == GigStatus.Published || gig.Status == GigStatus.Cancelled))
      .Where(gig => query.From != null || gig.EndsAtUtc > now)
      .OrderBy(gig => gig.StartsAtUtc)
      .ToListAsync(cancellationToken);

    var artistIds = scheduled
      .SelectMany(gig => gig.ArtistIds)
      .Distinct()
      .Select(id => new ArtistId(id))
      .ToList();

    var lineup = await artists.ListAsync(artist => artistIds.Contains(artist.Id), cancellationToken);
    var profiles = lineup.ToDictionary(artist => artist.Id.Value);

    var schedule = scheduled
      .Select(gig => new ScheduleGig(
        gig.Id.Value,
        gig.Date,
        gig.StartsAt,
        gig.EndsAt,
        gig.EndsNextDay,
        string.IsNullOrEmpty(gig.Title) ? profiles.GetValueOrDefault(gig.ArtistIds.FirstOrDefault())?.Name ?? "Live" : gig.Title,
        gig.ArtistIds
          .Select(id => profiles.TryGetValue(id, out var profile)
            ? new ScheduleArtist(id, profile.Name, profile.ImageUrl)
            : new ScheduleArtist(id, "Unknown artist"))
          .ToList(),
        gig.IsCancelled ? "Cancelled" : gig.EndsAtUtc <= now ? "Ended" : "Published",
        gig.StageId == gig.VenueId ? Gig.MainStageName : gig.StageName, gig.ImageUrl ?? profiles.GetValueOrDefault(gig.ArtistIds.FirstOrDefault())?.ImageUrl, gig.CustomerMessage,
        gig.GenreIds.Count > 0 ? gig.GenreIds : gig.ArtistIds.Where(profiles.ContainsKey)
          .SelectMany(id => profiles[id].GenreIds).Distinct().ToList(),
        gig.StartsNextDay, gig.StageId == gig.VenueId))
      .ToList();

    return new GetVenueScheduleResponse(venue.Id.Value, venue.Name, schedule,
      await offers.ForVenuesAsync([query.VenueId], cancellationToken));
  }
}
