namespace Cozy.Application.Ticketing.CheckInTicket;

public sealed class CheckInTicketHandler(ITicketRepository ticketRepository, IUnitOfWork unitOfWork)
  : IRequestHandler<CheckInTicketCommand, Result<CheckInTicketResponse>>
{
  public async Task<Result<CheckInTicketResponse>> Handle(
    CheckInTicketCommand command,
    CancellationToken cancellationToken)
  {
    var code = command.Code.Trim().ToUpperInvariant();
    var ticket = await ticketRepository.GetTicketByCodeAsync(code, cancellationToken);

    if (ticket is null)
    {
      return ApiError.From(TicketingErrorCode.TicketNotFound);
    }

    var checkedInAt = DateTimeOffset.UtcNow;
    ticket.CheckIn(checkedInAt);

    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CheckInTicketResponse(ticket.Id.Value, ticket.OwnerUserId, checkedInAt);
  }
}
