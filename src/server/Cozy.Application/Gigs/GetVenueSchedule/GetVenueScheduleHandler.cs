namespace Cozy.Application.Gigs.GetVenueSchedule;

using Cozy.Application.Abstractions;

public sealed class GetVenueScheduleHandler(
  IVenueRepository venueRepository,
  IGigRepository gigRepository,
  IArtistRepository artistRepository)
  : IRequestHandler<GetVenueScheduleQuery, Result<GetVenueScheduleResponse>>
{
  public async Task<Result<GetVenueScheduleResponse>> Handle(
    GetVenueScheduleQuery query,
    CancellationToken cancellationToken)
  {
    var venue = await venueRepository.GetAsync(new VenueId(query.VenueId), cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var from = query.From ?? today;
    var to = query.To ?? from.AddDays(30);

    var gigs = await gigRepository.ForVenueAsync(venue.Id.Value, from, to, cancellationToken);

    var artistIds = gigs.SelectMany(gig => gig.ArtistIds).Distinct().ToList();
    var artists = await artistRepository.GetManyAsync(artistIds, cancellationToken);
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
