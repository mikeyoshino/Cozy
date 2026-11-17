namespace Cozy.Features.Ticketing.CheckInTicket;

public sealed class CheckInTicketHandler(ITicketStore ticketStore, IUnitOfWork unitOfWork)
  : IRequestHandler<CheckInTicketRequest, Result<CheckInTicketResponse>>
{
  public async Task<Result<CheckInTicketResponse>> Handle(
    CheckInTicketRequest command,
    CancellationToken cancellationToken)
  {
    var code = command.Code.Trim().ToUpperInvariant();
    var ticket = await ticketStore.GetTicketByCodeAsync(code, cancellationToken);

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
