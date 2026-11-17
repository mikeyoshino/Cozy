namespace Cozy.Features.Gigs.GetVenueSchedule;

using Cozy.Features.Artists;
using Cozy.Features.Venues;

public sealed class GetVenueScheduleHandler(
  IVenueStore venueStore,
  IGigStore gigStore,
  IArtistStore artistStore)
  : IRequestHandler<GetVenueScheduleRequest, Result<GetVenueScheduleResponse>>
{
  public async Task<Result<GetVenueScheduleResponse>> Handle(
    GetVenueScheduleRequest query,
    CancellationToken cancellationToken)
  {
    var venue = await venueStore.GetAsync(new VenueId(query.VenueId), cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var from = query.From ?? today;
    var to = query.To ?? from.AddDays(30);

    var gigs = await gigStore.ForVenueAsync(venue.Id.Value, from, to, cancellationToken);

    var artistIds = gigs.SelectMany(gig => gig.ArtistIds).Distinct().ToList();
    var artists = await artistStore.GetManyAsync(artistIds, cancellationToken);
    var artistLookup = artists.ToDictionary(artist => artist.Id.Value, artist => artist.Name);

    var gigDtos = gigs
      .Select(gig => new ScheduleGig(
        gig.Id.Value,
        gig.Date,
        gig.StartsAt,
        gig.EndsAt,
        gig.EndsNextDay,
        gig.Title,
        gig.ArtistIds
          .Select(artistId => new ScheduleArtist(
            artistId,
            artistLookup.GetValueOrDefault(artistId, "Unknown artist")))
          .ToList()))
      .ToList();

    return new GetVenueScheduleResponse(venue.Id.Value, venue.Name, gigDtos);
  }
}
