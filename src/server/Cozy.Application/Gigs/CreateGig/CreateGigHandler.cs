namespace Cozy.Application.Gigs.CreateGig;

using Cozy.Contracts.Gigs.CreateGig;

public sealed class CreateGigHandler(IAppDbContext db, ICurrentUser currentUser)
  : IRequestHandler<CreateGigCommand, Result<CreateGigResponse>>
{
  public async Task<Result<CreateGigResponse>> Handle(
    CreateGigCommand command,
    CancellationToken cancellationToken)
  {
    var venue = await db.Venues
      .FirstOrDefaultAsync(venue => venue.Id == new VenueId(command.VenueId), cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    if (!venue.IsOwnedBy(currentUser.UserId))
    {
      return ApiError.From(GigsErrorCode.NotVenueOwner);
    }

    var artistIds = command.ArtistIds.Distinct().Select(id => new ArtistId(id)).ToList();
    var foundArtists = await db.Artists.CountAsync(artist => artistIds.Contains(artist.Id), cancellationToken);

    if (foundArtists != artistIds.Count)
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

    db.Gigs.Add(gig);
    await db.SaveChangesAsync(cancellationToken);

    return new CreateGigResponse(gig.Id.Value);
  }
}
