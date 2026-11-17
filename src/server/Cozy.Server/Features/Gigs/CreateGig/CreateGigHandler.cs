namespace Cozy.Features.Gigs.CreateGig;

using Cozy.Features.Artists;
using Cozy.Features.Venues;
using Cozy.Platform.Identity;

public sealed class CreateGigHandler(
  IVenueStore venueStore,
  IArtistStore artistStore,
  IGigStore gigStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreateGigRequest, Result<CreateGigResponse>>
{
  public async Task<Result<CreateGigResponse>> Handle(
    CreateGigRequest command,
    CancellationToken cancellationToken)
  {
    var venue = await venueStore.GetAsync(new VenueId(command.VenueId), cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    if (!venue.IsOwnedBy(currentUser.UserId))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var artists = await artistStore.GetManyAsync(command.ArtistIds, cancellationToken);
    if (artists.Count != command.ArtistIds.Distinct().Count())
    {
      return ApiError.From(ArtistsErrorCode.ArtistNotFound);
    }

    var gig = Gig.Schedule(
      venue.Id.Value,
      command.Date,
      command.StartsAt,
      command.EndsAt,
      command.Title,
      command.ArtistIds);

    gigStore.Add(gig);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateGigResponse(gig.Id.Value);
  }
}
