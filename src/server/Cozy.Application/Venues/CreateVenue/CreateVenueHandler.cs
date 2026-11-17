namespace Cozy.Application.Venues.CreateVenue;

using Cozy.Application.Abstractions;

public sealed class CreateVenueHandler(
  IVenueRepository venueRepository,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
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

    venueRepository.Add(venue);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateVenueResponse(venue.Id.Value);
  }
}
