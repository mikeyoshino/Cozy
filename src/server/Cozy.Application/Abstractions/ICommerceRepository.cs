namespace Cozy.Application.Abstractions;

using Cozy.Contracts.Features.Promotions;

public sealed record PhysicalTableAlias(Guid TableId, string Code);

public interface ICommerceRepository
{
  Task<PhysicalTableAlias[]> TableAliasesAsync(Guid venue, Guid[] tableIds, CancellationToken ct);
  Task<TicketOption[]> AvailableTicketsAsync(Guid venue, DateTimeOffset now, CancellationToken ct);
  Task<TicketType?> LockTicketStockAsync(Guid ticketTypeId, CancellationToken ct);
  Task RecordEngagementAsync(Guid dealId, Guid eventId, string viewer, bool isClick, DateTimeOffset occurredAt, CancellationToken ct);
  Task MarkNotificationReadAsync(Guid userId, Guid messageId, DateTimeOffset readAt, CancellationToken ct);
}
