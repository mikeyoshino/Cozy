namespace Cozy.Infrastructure.Persistence.Repositories;

public sealed class TicketRepository(CozyDbContext dbContext) : ITicketRepository
{
  public Task<TicketType?> GetTicketTypeAsync(TicketTypeId id, CancellationToken cancellationToken) =>
    dbContext.TicketTypes.FirstOrDefaultAsync(ticketType => ticketType.Id == id, cancellationToken);

  public Task<Ticket?> GetTicketAsync(TicketId id, CancellationToken cancellationToken) =>
    dbContext.Tickets.FirstOrDefaultAsync(ticket => ticket.Id == id, cancellationToken);

  public Task<Ticket?> GetTicketByCodeAsync(string code, CancellationToken cancellationToken) =>
    dbContext.Tickets.FirstOrDefaultAsync(ticket => ticket.Code == code, cancellationToken);

  public async Task<IReadOnlyList<Ticket>> ForOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
    await dbContext.Tickets
      .Where(ticket => ticket.OwnerUserId == ownerUserId)
      .OrderByDescending(ticket => ticket.Id)
      .ToListAsync(cancellationToken);

  public void AddOrder(TicketOrder order) => dbContext.TicketOrders.Add(order);

  public void AddTicket(Ticket ticket) => dbContext.Tickets.Add(ticket);
}
