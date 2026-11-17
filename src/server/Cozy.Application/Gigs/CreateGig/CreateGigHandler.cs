namespace Cozy.Application.Gigs.CreateGig;

using Cozy.Application.Abstractions;

public sealed class CreateGigHandler(
  IVenueRepository venueRepository,
  IArtistRepository artistRepository,
  IGigRepository gigRepository,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreateGigCommand, Result<CreateGigResponse>>
{
  public async Task<Result<CreateGigResponse>> Handle(
    CreateGigCommand command,
    CancellationToken cancellationToken)
  {
    var venue = await venueRepository.GetAsync(new VenueId(command.VenueId), cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    if (!venue.IsOwnedBy(currentUser.UserId))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var artists = await artistRepository.GetManyAsync(command.ArtistIds, cancellationToken);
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

    gigRepository.Add(gig);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateGigResponse(gig.Id.Value);
  }
}
