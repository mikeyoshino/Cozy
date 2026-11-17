namespace Cozy.Features.Gigs.GetVenueSchedule;

using Cozy.Features.Artists;
using Cozy.Features.Venues;

public sealed class GetVenueScheduleHandler(
  IVenueStore venueStore,
  IGigStore gigStore,
  IArtistStore artistStore)
  : IRequestHandler<GetVenueSchedule.Query, Result<GetVenueSchedule.Response>>
{
  public async Task<Result<GetVenueSchedule.Response>> Handle(
    GetVenueSchedule.Query query,
    CancellationToken cancellationToken)
  {
    var venue = await venueStore.GetAsync(new VenueId(query.VenueId), cancellationToken);

    if (venue is null)
    {
      return ApiProblem.NotFound("venue_not_found", "ไม่พบร้านที่ระบุ");
    }

    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var from = query.From ?? today;
    var to = query.To ?? from.AddDays(30);

    var gigs = await gigStore.ForVenueAsync(venue.Id.Value, from, to, cancellationToken);

    var artistIds = gigs.SelectMany(gig => gig.ArtistIds).Distinct().ToList();
    var artists = await artistStore.GetManyAsync(artistIds, cancellationToken);
    var artistLookup = artists.ToDictionary(artist => artist.Id.Value, artist => artist.Name);

    var gigDtos = gigs
      .Select(gig => new GetVenueSchedule.GigDto(
        gig.Id.Value,
        gig.Date,
        gig.StartsAt,
        gig.EndsAt,
        gig.EndsNextDay,
        gig.Title,
        gig.ArtistIds
          .Select(artistId => new GetVenueSchedule.ArtistDto(
            artistId,
            artistLookup.GetValueOrDefault(artistId, "Unknown artist")))
          .ToList()))
      .ToList();

    return new GetVenueSchedule.Response(venue.Id.Value, venue.Name, gigDtos);
  }
}
