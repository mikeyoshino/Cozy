namespace Cozy.Application.Features.Venues.GetVenue;

using Cozy.Contracts.Features.Venues.GetVenue;

public sealed class GetVenueHandler(IRepository<Venue> venues, IVenueBookingProfile? bookingProfile = null)
  : IRequestHandler<GetVenueQuery, Result<GetVenueResponse>>
{
  public async Task<Result<GetVenueResponse>> Handle(
    GetVenueQuery query,
    CancellationToken cancellationToken)
  {
    var venue = await venues.FindAsync(
      venue => venue.Id == new VenueId(query.VenueId),
      cancellationToken);

    if (venue is null || !venue.IsActive)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    var profile = bookingProfile == null ? null : await bookingProfile.ReadAsync(venue.Id.Value, venue.TimeZoneId, cancellationToken);
    return new GetVenueResponse(
      venue.Id.Value,
      venue.Name,
      venue.AddressLine,
      venue.Latitude,
      venue.Longitude,
      venue.GenreIds,
      venue.VenueType,
      venue.TimeZoneId,
      profile?.CoverImageUrl,
      profile?.DisplayHours);
  }
}
