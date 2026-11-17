namespace Cozy.Application.Abstractions;

public interface ITicketRepository
{
  Task<TicketType?> GetTicketTypeAsync(TicketTypeId id, CancellationToken cancellationToken);

  Task<Ticket?> GetTicketAsync(TicketId id, CancellationToken cancellationToken);

  Task<Ticket?> GetTicketByCodeAsync(string code, CancellationToken cancellationToken);

  Task<IReadOnlyList<Ticket>> ForOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken);

  void AddOrder(TicketOrder order);

  void AddTicket(Ticket ticket);
}
