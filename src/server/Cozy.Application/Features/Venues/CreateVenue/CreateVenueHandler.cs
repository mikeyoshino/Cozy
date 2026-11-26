namespace Cozy.Application.Features.Venues.CreateVenue;

using Cozy.Contracts.Features.Venues.CreateVenue;

public sealed class CreateVenueHandler(
  IRepository<Venue> venues,
  IUnitOfWork unitOfWork,
  ICurrentUser currentUser)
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
      command.GenreIds,
      timeZoneId: command.TimeZoneId);

    venues.Add(venue);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateVenueResponse(venue.Id.Value);
  }
}
