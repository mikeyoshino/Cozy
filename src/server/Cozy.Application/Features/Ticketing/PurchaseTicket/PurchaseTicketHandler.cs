namespace Cozy.Application.Features.Ticketing.PurchaseTicket;

using Cozy.Contracts.Features.Ticketing.PurchaseTicket;

public sealed class PurchaseTicketHandler(IRegularTicketSales sales) : IRequestHandler<PurchaseTicketCommand, Result<PurchaseTicketResponse>>
{
  public Task<Result<PurchaseTicketResponse>> Handle(PurchaseTicketCommand command, CancellationToken cancellationToken)
    => sales.PurchaseTickets(command, cancellationToken);
}
