namespace Cozy.Application.Features.Gigs.CreateGig;

using Cozy.Contracts.Features.Gigs.CreateGig;

public sealed class CreateGigHandler(
  IRepository<Venue> venues,
  IRepository<Artist> artists,
  IRepository<Gig> gigs,
  IUnitOfWork unitOfWork,
  ICurrentUser currentUser)
  : IRequestHandler<CreateGigCommand, Result<CreateGigResponse>>
{
  public async Task<Result<CreateGigResponse>> Handle(
    CreateGigCommand command,
    CancellationToken cancellationToken)
  {
    var venue = await venues.FindAsync(
      venue => venue.Id == new VenueId(command.VenueId),
      cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    if (!venue.IsOwnedBy(currentUser.UserId))
    {
      return ApiError.From(GigsErrorCode.NotVenueOwner);
    }

    var artistIds = command.ArtistIds.Distinct().Select(id => new ArtistId(id)).ToList();
    var foundArtists = await artists.ListAsync(artist => artistIds.Contains(artist.Id), cancellationToken);

    if (foundArtists.Count != artistIds.Count)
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

    gigs.Add(gig);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateGigResponse(gig.Id.Value);
  }
}
