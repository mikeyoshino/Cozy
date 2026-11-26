namespace Cozy.Infrastructure.Persistence.Repositories;

using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Promotions;
using Cozy.Infrastructure.Features.Promotions;

public sealed class CommerceRepository(CozyDbContext db) : ICommerceRepository
{
  public Task<PhysicalTableAlias[]> TableAliasesAsync(Guid venue, Guid[] tableIds, CancellationToken ct)
  {
    var keys = tableIds.Select(id => id.ToString()).ToArray();
    return db.Database.SqlQuery<PhysicalTableAlias>($"""
      SELECT DISTINCT (item->>'TableId')::uuid AS "TableId", upper(trim(item->>'Label')) AS "Code"
      FROM venue_floor_revisions AS revision
      CROSS JOIN LATERAL jsonb_array_elements(revision.objects_json) AS item
      WHERE revision.venue_id = {venue} AND item->>'TableId' = ANY({keys})
      """).ToArrayAsync(ct);
  }

  // Keep outstanding holds and stock counters in the same database snapshot when the expiry worker is running.
  public Task<TicketOption[]> AvailableTicketsAsync(Guid venue, DateTimeOffset now, CancellationToken ct) =>
    db.Database.SqlQuery<TicketOption>($"""
      SELECT t.id AS "Id", g.id AS "GigId", t.name AS "Name", t.price AS "Price",
             CASE WHEN {TicketType.SalesOpenAt(now)} THEN t.capacity - t.sold + COALESCE(h.quantity, 0) ELSE 0 END AS "Available",
             g.title AS "GigTitle", g.starts_at_utc AS "StartsAtUtc"
      FROM ticket_types t
      JOIN gigs g ON g.id = t.gig_id
      JOIN venues v ON v.id = g.venue_id
      LEFT JOIN (
        SELECT ticket_type_id, SUM(quantity)::integer AS quantity
        FROM promotion_reservations
        WHERE venue_id = {venue} AND status = {nameof(ReservationStatus.Held)} AND expires_at <= {now} AND ticket_type_id IS NOT NULL
        GROUP BY ticket_type_id
      ) h ON h.ticket_type_id = t.id
      WHERE v.id = {venue} AND v.is_active AND g.status = {(int)GigStatus.Published} AND g.ends_at_utc > {now}
      ORDER BY g.starts_at_utc, t.name, t.id
      """).ToArrayAsync(ct);

  public Task<TicketType?> LockTicketStockAsync(Guid ticketTypeId, CancellationToken ct) =>
    db.TicketTypes.FromSqlInterpolated($"SELECT * FROM ticket_types WHERE id = {ticketTypeId} FOR UPDATE")
      .SingleOrDefaultAsync(ct);

  public Task RecordEngagementAsync(Guid dealId, Guid eventId, string viewer, bool isClick, DateTimeOffset occurredAt, CancellationToken ct) =>
    db.Database.ExecuteSqlInterpolatedAsync($"""
      INSERT INTO deal_engagements (id, deal_id, event_id, viewer, is_click, occurred_at)
      VALUES ({Guid.NewGuid()}, {dealId}, {eventId}, {viewer}, {isClick}, {occurredAt})
      ON CONFLICT DO NOTHING
      """, ct);

  public Task MarkNotificationReadAsync(Guid userId, Guid messageId, DateTimeOffset readAt, CancellationToken ct) =>
    db.Set<BookingInboxMessage>().Where(message => message.Id == messageId && message.UserId == userId && message.ReadAt == null)
      .ExecuteUpdateAsync(set => set.SetProperty(message => message.ReadAt, readAt), ct);
}
