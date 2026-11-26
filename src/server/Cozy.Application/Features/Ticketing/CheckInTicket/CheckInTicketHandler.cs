namespace Cozy.Application.Features.Ticketing.CheckInTicket;

using Cozy.Contracts.Features.Ticketing.CheckInTicket;

public sealed class CheckInTicketHandler(
  IRepository<Ticket> tickets,
  IRepository<TicketType> ticketTypes,
  IRepository<Gig> gigs,
  IRepository<Venue> venues,
  IClubAccess access,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork,
  ITransactionLocks locks)
  : IRequestHandler<CheckInTicketCommand, Result<CheckInTicketResponse>>
{
  public async Task<Result<CheckInTicketResponse>> Handle(
    CheckInTicketCommand command,
    CancellationToken cancellationToken)
  {
    var code = command.Code.Trim().ToUpperInvariant();
    var ticket = await tickets.FindAsync(ticket => ticket.Code == code, cancellationToken);

    if (ticket is null)
    {
      return ApiError.From(TicketingErrorCode.TicketNotFound);
    }

    var ticketType = await ticketTypes.FindAsync(
      type => type.Id == new TicketTypeId(ticket.TicketTypeId), cancellationToken);
    var gig = ticketType is null ? null : await gigs.FindAsync(
      gig => gig.Id == new GigId(ticketType.GigId), cancellationToken);
    var venue = gig is null ? null : await venues.FindAsync(
      venue => venue.Id == new VenueId(gig.VenueId), cancellationToken);

    if (venue is null || !await access.HasPermissionAsync(currentUser.UserId, venue.Id.Value, Cozy.Contracts.Club.ClubPermission.BenefitsRedeem, cancellationToken))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    return await unitOfWork.ExecuteInTransactionAsync<Result<CheckInTicketResponse>>(async () =>
    {
      await locks.LockVenueAsync(venue.Id.Value, cancellationToken);
      var current = await tickets.FindAsync(item => item.Code == code, cancellationToken);
      if (current is null)
      {
        return ApiError.From(TicketingErrorCode.TicketNotFound);
      }
      if (await unitOfWork.Repository<Cozy.Domain.Features.Promotions.BookingLine>().Query()
        .AnyAsync(line => line.OrderId == current.TicketOrderId, cancellationToken))
      {
        return ApiError.From(TicketingErrorCode.InvalidState, "Use the venue and service night check-in for this ticket.");
      }
      var checkedInAt = current.CheckedInAt ?? DateTimeOffset.UtcNow;
      if (current.Status != TicketStatus.CheckedIn)
      {
        current.CheckIn(checkedInAt);
        await unitOfWork.SaveChangesAsync(cancellationToken);
      }
      return new CheckInTicketResponse(current.Id.Value, current.OwnerUserId, checkedInAt);
    }, cancellationToken);
  }
}
