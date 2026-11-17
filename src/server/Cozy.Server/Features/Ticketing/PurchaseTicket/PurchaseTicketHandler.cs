namespace Cozy.Features.Ticketing.PurchaseTicket;

using Cozy.Platform.Identity;

public sealed class PurchaseTicketHandler(
  ITicketStore ticketStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<PurchaseTicketRequest, Result<PurchaseTicketResponse>>
{
  /// <remarks>
  /// Payment is treated as already captured in this slice: the provider webhook will call
  /// <c>TicketOrder.MarkPaid</c> once the payment integration lands (ADR-0005).
  /// </remarks>
  public async Task<Result<PurchaseTicketResponse>> Handle(
    PurchaseTicketRequest command,
    CancellationToken cancellationToken)
  {
    var ticketType = await ticketStore.GetTicketTypeAsync(new TicketTypeId(command.TicketTypeId), cancellationToken);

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
    ticketStore.AddOrder(order);

    var codes = new List<string>(command.Quantity);

    for (var index = 0; index < command.Quantity; index++)
    {
      var ticket = Ticket.Issue(order.Id.Value, ticketType.Id.Value, currentUser.UserId, ticketType.Price);
      ticketStore.AddTicket(ticket);
      codes.Add(ticket.Code);
    }

    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new PurchaseTicketResponse(order.Id.Value, order.Total, codes);
  }
}
