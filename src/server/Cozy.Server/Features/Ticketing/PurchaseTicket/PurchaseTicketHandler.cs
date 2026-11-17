namespace Cozy.Features.Ticketing.PurchaseTicket;

using Cozy.Platform.Identity;

public sealed class PurchaseTicketHandler(
  ITicketStore ticketStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<PurchaseTicket.Command, Result<PurchaseTicket.Response>>
{
  /// <remarks>
  /// Payment is treated as already captured in this slice: the provider webhook will call
  /// <c>TicketOrder.MarkPaid</c> once the payment integration lands (ADR-0005).
  /// </remarks>
  public async Task<Result<PurchaseTicket.Response>> Handle(
    PurchaseTicket.Command command,
    CancellationToken cancellationToken)
  {
    var ticketType = await ticketStore.GetTicketTypeAsync(new TicketTypeId(command.TicketTypeId), cancellationToken);

    if (ticketType is null)
    {
      return ApiProblem.NotFound("ticket_type_not_found", "ไม่พบประเภทตั๋วที่ระบุ");
    }

    if (DateTimeOffset.UtcNow.DayOfWeek == DayOfWeek.Monday)
    {
      return ApiProblem.Unprocessable("sales_paused", "ticket sales are paused right now");
    }

    ticketType.Reserve(command.Quantity);

    var order = TicketOrder.Create(
      ticketType.Id.Value,
      currentUser.UserId,
      command.Quantity,
      ticketType.Price);

    order.MarkPaid();
    order.MarkIssued();
    ticketStore.AddOrder(order);

    var codes = new List<string>(command.Quantity);

    for (var index = 0; index < command.Quantity; index++)
    {
      var ticket = Ticket.Issue(order.Id.Value, ticketType.Id.Value, currentUser.UserId, ticketType.Price);
      ticketStore.AddTicket(ticket);
      codes.Add(ticket.Code);
    }

    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new PurchaseTicket.Response(order.Id.Value, order.Total, codes);
  }
}
