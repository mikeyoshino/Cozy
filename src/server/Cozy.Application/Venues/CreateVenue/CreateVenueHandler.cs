namespace Cozy.Application.Venues.CreateVenue;

using Cozy.Contracts.Venues.CreateVenue;

public sealed class CreateVenueHandler(IAppDbContext db, ICurrentUser currentUser)
  : IRequestHandler<CreateVenueCommand, Result<CreateVenueResponse>>
{
  public async Task<Result<CreateVenueResponse>> Handle(
    CreateVenueCommand command,
    CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated)
    {
      return ApiError.From(CommonErrorCode.Unauthorized);
    }

    var venue = Venue.Create(
      command.Name,
      command.AddressLine,
      command.Latitude,
      command.Longitude,
      currentUser.UserId,
      command.GenreIds);

    db.Venues.Add(venue);
    await db.SaveChangesAsync(cancellationToken);

    return new CreateVenueResponse(venue.Id.Value);
  }
}
