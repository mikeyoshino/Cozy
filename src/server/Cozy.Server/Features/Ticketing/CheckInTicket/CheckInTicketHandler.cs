namespace Cozy.Features.Ticketing.CheckInTicket;

public sealed class CheckInTicketHandler(ITicketStore ticketStore, IUnitOfWork unitOfWork)
  : IRequestHandler<CheckInTicket.Command, Result<CheckInTicket.Response>>
{
  public async Task<Result<CheckInTicket.Response>> Handle(
    CheckInTicket.Command command,
    CancellationToken cancellationToken)
  {
    var code = command.Code.Trim().ToUpperInvariant();
    var ticket = await ticketStore.GetTicketByCodeAsync(code, cancellationToken);

    if (ticket is null)
    {
      return ApiProblem.NotFound("ticket_not_found", "ไม่พบตั๋วนี้ในระบบ");
    }

    var checkedInAt = DateTimeOffset.UtcNow;
    ticket.CheckIn(checkedInAt);

    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CheckInTicket.Response(ticket.Id.Value, ticket.OwnerUserId, checkedInAt);
  }
}
