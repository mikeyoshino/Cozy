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
  : IRequestHandler<CreateGig.Command, Result<CreateGig.Response>>
{
  public async Task<Result<CreateGig.Response>> Handle(
    CreateGig.Command command,
    CancellationToken cancellationToken)
  {
    var venue = await venueStore.GetAsync(new VenueId(command.VenueId), cancellationToken);

    if (venue is null)
    {
      return ApiProblem.NotFound("venue_not_found", "ไม่พบร้านที่ระบุ");
    }

    if (!venue.IsOwnedBy(currentUser.UserId))
    {
      return ApiProblem.Forbidden("only the venue owner can manage its schedule");
    }

    var artists = await artistStore.GetManyAsync(command.ArtistIds, cancellationToken);
    if (artists.Count != command.ArtistIds.Distinct().Count())
    {
      return ApiProblem.Unprocessable("artist_not_found", "one or more artists do not exist");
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

    return new CreateGig.Response(gig.Id.Value);
  }
}
