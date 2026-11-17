namespace Cozy.Application.Ticketing.PurchaseTicket;

using Cozy.Contracts.Ticketing.PurchaseTicket;

public sealed class PurchaseTicketHandler(IAppDbContext db, ICurrentUser currentUser)
  : IRequestHandler<PurchaseTicketCommand, Result<PurchaseTicketResponse>>
{
  /// <remarks>
  /// Payment is treated as already captured here; the provider webhook will flip the order to
  /// paid once the payment integration lands (ADR-0005).
  /// </remarks>
  public async Task<Result<PurchaseTicketResponse>> Handle(
    PurchaseTicketCommand command,
    CancellationToken cancellationToken)
  {
    var ticketType = await db.TicketTypes
      .FirstOrDefaultAsync(type => type.Id == new TicketTypeId(command.TicketTypeId), cancellationToken);

    if (ticketType is null)
    {
      return ApiError.From(TicketingErrorCode.TicketTypeNotFound);
    }

    if (DateTimeOffset.UtcNow.DayOfWeek == DayOfWeek.Monday)
    {
      return ApiError.From(TicketingErrorCode.SalesPaused);
    }

    ticketType.Reserve(command.Quantity);

    var order = TicketOrder.Create(
      ticketType.Id.Value,
      currentUser.UserId,
      command.Quantity,
      ticketType.Price);

    order.MarkPaid();
    order.MarkIssued();
    db.TicketOrders.Add(order);

    var codes = new List<string>(command.Quantity);

    for (var index = 0; index < command.Quantity; index++)
    {
      var ticket = Ticket.Issue(order.Id.Value, ticketType.Id.Value, currentUser.UserId, ticketType.Price);
      db.Tickets.Add(ticket);
      codes.Add(ticket.Code);
    }

    await db.SaveChangesAsync(cancellationToken);

    return new PurchaseTicketResponse(order.Id.Value, order.Total, codes);
  }
}
