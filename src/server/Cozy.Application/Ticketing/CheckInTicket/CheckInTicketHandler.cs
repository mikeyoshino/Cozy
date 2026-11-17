namespace Cozy.Application.Ticketing.CheckInTicket;

using Cozy.Contracts.Ticketing.CheckInTicket;

public sealed class CheckInTicketHandler(IAppDbContext db)
  : IRequestHandler<CheckInTicketCommand, Result<CheckInTicketResponse>>
{
  public async Task<Result<CheckInTicketResponse>> Handle(
    CheckInTicketCommand command,
    CancellationToken cancellationToken)
  {
    var code = command.Code.Trim().ToUpperInvariant();

    var ticket = await db.Tickets
      .FirstOrDefaultAsync(ticket => ticket.Code == code, cancellationToken);

    if (ticket is null)
    {
      return ApiError.From(TicketingErrorCode.TicketNotFound);
    }

    var checkedInAt = DateTimeOffset.UtcNow;
    ticket.CheckIn(checkedInAt);

    await db.SaveChangesAsync(cancellationToken);

    return new CheckInTicketResponse(ticket.Id.Value, ticket.OwnerUserId, checkedInAt);
  }
}
