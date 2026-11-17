namespace Cozy.Application.Venues.GetVenue;

using Cozy.Contracts.Venues.GetVenue;

public sealed class GetVenueHandler(IAppDbContext db)
  : IRequestHandler<GetVenueQuery, Result<GetVenueResponse>>
{
  public async Task<Result<GetVenueResponse>> Handle(
    GetVenueQuery query,
    CancellationToken cancellationToken)
  {
    var venue = await db.Venues
      .AsNoTracking()
      .FirstOrDefaultAsync(venue => venue.Id == new VenueId(query.VenueId), cancellationToken);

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
