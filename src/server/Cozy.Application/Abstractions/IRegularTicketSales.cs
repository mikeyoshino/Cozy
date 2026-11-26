namespace Cozy.Application.Abstractions;

using Cozy.Contracts.Features.Ticketing.PurchaseTicket;

public interface IRegularTicketSales
{
  Task<Result<PurchaseTicketResponse>> PurchaseTickets(PurchaseTicketCommand command, CancellationToken ct);
}
