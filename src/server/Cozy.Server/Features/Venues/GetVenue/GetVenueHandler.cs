namespace Cozy.Features.Venues.GetVenue;

public sealed class GetVenueHandler(IVenueStore venueStore)
  : IRequestHandler<GetVenueRequest, Result<GetVenueResponse>>
{
  public async Task<Result<GetVenueResponse>> Handle(
    GetVenueRequest query,
    CancellationToken cancellationToken)
  {
    var venue = await venueStore.GetAsync(new VenueId(query.VenueId), cancellationToken);

    if (venue is null || !venue.IsActive)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    return new GetVenueResponse(
      venue.Id.Value,
      venue.Name,
      venue.AddressLine,
      venue.Latitude,
      venue.Longitude,
      venue.GenreIds);
  }
}
