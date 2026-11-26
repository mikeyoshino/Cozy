namespace Cozy.Application.Features.Gigs.CreateGig;

using Cozy.Contracts.Features.Gigs.CreateGig;

public sealed class CreateGigHandler(
  IRepository<Venue> venues,
  IRepository<Artist> artists,
  IRepository<Gig> gigs,
  IUnitOfWork unitOfWork,
  ITransactionLocks locks,
  IClubTeamService access,
  ICurrentUser currentUser,
  TimeProvider clock)
  : IRequestHandler<CreateGigCommand, Result<CreateGigResponse>>
{
  public Task<Result<CreateGigResponse>> Handle(
    CreateGigCommand command,
    CancellationToken cancellationToken) =>
    unitOfWork.ExecuteInTransactionAsync(() => CreateAsync(command, cancellationToken), cancellationToken);

  private async Task<Result<CreateGigResponse>> CreateAsync(CreateGigCommand command, CancellationToken cancellationToken)
  {
    await locks.LockVenueAsync(command.VenueId, cancellationToken);
    var venue = await venues.FindAsync(
      venue => venue.Id == new VenueId(command.VenueId),
      cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    if (!await access.HasPermissionAsync(currentUser.UserId, venue.Id.Value, Cozy.Contracts.Club.ClubPermission.SchedulePublish, cancellationToken))
    {
      return ApiError.From(GigsErrorCode.NotVenueOwner);
    }

    var artistIds = command.ArtistIds.Distinct().Select(id => new ArtistId(id)).ToList();
    var foundArtists = await artists.ListAsync(artist => artistIds.Contains(artist.Id)
      && (artist.IsReviewed || artist.SourceVenueId == command.VenueId), cancellationToken);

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
      command.ArtistIds,
      venue.TimeZoneId);

    var now = clock.GetUtcNow();
    if (gig.CalendarStartDate < PerformanceTime.CalendarDate(now, venue.TimeZoneId))
    {
      return ApiError.From(CommonErrorCode.Conflict, "Past calendar dates are read-only.");
    }

    if (gig.EndsAtUtc <= now)
    {
      return ApiError.From(CommonErrorCode.Conflict, "The new time is in the past.");
    }

    if (await PerformanceConflicts.FindAsync(gigs, command.VenueId, [gig], cancellationToken) is string conflict)
    {
      return ApiError.From(CommonErrorCode.Conflict, conflict);
    }

    gigs.Add(gig);
    access.StageAudit(command.VenueId, "performance.create", gig.Id.Value, null, new
    {
      gig.Version,
      gig.Title,
      gig.ArtistIds,
      gig.StageId,
      gig.Date,
      gig.StartsAtUtc,
      gig.EndsAtUtc
    });
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreateGigResponse(gig.Id.Value);
  }
}
