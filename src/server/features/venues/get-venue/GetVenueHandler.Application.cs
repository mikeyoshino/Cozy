namespace Cozy.Features.Venues.GetVenue;

public sealed class GetVenueHandler(IVenueStore venueStore)
  : IRequestHandler<GetVenue.Query, Result<GetVenue.Response>>
{
  public async Task<Result<GetVenue.Response>> Handle(
    GetVenue.Query query,
    CancellationToken cancellationToken)
  {
    var venue = await venueStore.GetAsync(new VenueId(query.VenueId), cancellationToken);

    if (venue is null || !venue.IsActive)
    {
      return ApiProblem.NotFound("venue_not_found", "ไม่พบร้านที่ระบุ");
    }

    return new GetVenue.Response(
      venue.Id.Value,
      venue.Name,
      venue.AddressLine,
      venue.Latitude,
      venue.Longitude,
      venue.GenreIds);
  }
}
