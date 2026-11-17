namespace Cozy.Features.Venues.CreateVenue;

using Cozy.Platform.Identity;

public sealed class CreateVenueHandler(
  IVenueStore venueStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreateVenue.Command, Result<CreateVenue.Response>>
{
  public async Task<Result<CreateVenue.Response>> Handle(
    CreateVenue.Command command,
    CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated)
    {
      return ApiProblem.Unauthorized("sign-in required");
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

    return new CreateVenue.Response(venue.Id.Value);
  }
}
