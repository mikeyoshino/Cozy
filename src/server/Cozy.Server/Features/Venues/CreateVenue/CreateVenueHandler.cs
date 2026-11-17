namespace Cozy.Features.Venues.CreateVenue;

using Cozy.Platform.Identity;

public sealed class CreateVenueHandler(
  IVenueStore venueStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreateVenueRequest, Result<CreateVenueResponse>>
{
  public async Task<Result<CreateVenueResponse>> Handle(
    CreateVenueRequest command,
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

    venueStore.Add(venue);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateVenueResponse(venue.Id.Value);
  }
}
