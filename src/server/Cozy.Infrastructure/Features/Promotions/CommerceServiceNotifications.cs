namespace Cozy.Infrastructure.Features.Promotions;

using Cozy.Contracts.Features.Promotions;
using Cozy.Infrastructure.Features.Gigs;

public sealed partial class CommerceService
{
  private const string ScheduleChange = "ScheduleChange";
  private const string Cancellation = "CancellationReview";

  public async Task<NotificationPreference> GetPreference(Guid venue, CancellationToken ct)
  {
    RequireCustomer();
    var row = await bookingInboxPreferenceRepository.Query().AsNoTracking()
      .SingleOrDefaultAsync(x => x.UserId == current.UserId && x.VenueId == venue, ct);
    return new(venue, row?.Enabled ?? false, row?.Version ?? 0);
  }

  public Task<NotificationPreference> SetPreference(Guid venue, SetNotificationPreference input, CancellationToken ct)
  {
    RequireCustomer();
    return Write(venue, async () =>
    {
      Check(await venueRepository.Query().AnyAsync(x => x.Id == new VenueId(venue), ct), "venueId", "Venue not found.", 404);
      var row = await bookingInboxPreferenceRepository.FindByKeyAsync([current.UserId, venue], ct);
      MatchVersion(row?.Version ?? 0, input.Version);

      if (row?.Enabled == input.Enabled)
      {
        return new NotificationPreference(venue, row.Enabled, row.Version);
      }

      if (row == null)
      {
        row = new BookingInboxPreference { VenueId = venue, UserId = current.UserId };
        bookingInboxPreferenceRepository.Add(row);
      }
      row.Enabled = input.Enabled;
      row.Version++;
      row.ChangedAt = Now;
      return new NotificationPreference(venue, row.Enabled, row.Version);
    }, ct);
  }

  // Outbox rows are written only for affected reservations or tickets. Re-read consent at
  // delivery so disabling the channel takes effect even while an update is waiting.
  private IQueryable<PerformanceFollowUp> DueMessages(DateTimeOffset now)
  {
    var changesAfter = now.AddMinutes(-15);
    var cancellationsAfter = now.AddMinutes(-1);
    return from followUp in performanceFollowUpRepository.Query().AsNoTracking()
           join pref in bookingInboxPreferenceRepository.Query() on new { followUp.UserId, followUp.VenueId } equals new { pref.UserId, pref.VenueId }
           where pref.Enabled && followUp.CreatedAt >= pref.ChangedAt && followUp.CreatedAt <= now
             && (followUp.Kind == ScheduleChange || followUp.Kind == Cancellation)
             && !bookingInboxMessageRepository.Query().Any(m => m.UserId == followUp.UserId && m.VenueId == followUp.VenueId &&
               m.GigId == followUp.GigId && m.PerformanceVersion >= followUp.Version)
             && !bookingInboxMessageRepository.Query().Any(m => m.UserId == followUp.UserId && m.VenueId == followUp.VenueId &&
               m.Kind == followUp.Kind && m.DeliveredAt > (followUp.Kind == Cancellation ? cancellationsAfter : changesAfter))
           select followUp;
  }

  public async Task DeliverPendingNotifications(Guid? onlyUser, CancellationToken ct)
  {
    var due = DueMessages(Now);
    if (onlyUser is Guid id)
    {
      due = due.Where(x => x.UserId == id);
    }

    var recipients = await due.Select(x => new { x.UserId, x.VenueId }).Distinct().Take(200).ToListAsync(ct);
    foreach (var recipient in recipients)
    {
      await Write(recipient.VenueId, async () =>
      {
        var now = Now;
        var pending = await DueMessages(now).Where(x => x.UserId == recipient.UserId && x.VenueId == recipient.VenueId)
          .OrderByDescending(x => x.Version).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id).ToListAsync(ct);
        // Coalesce obsolete set times and duplicate bookings for one recipient/performance.
        var latest = pending.GroupBy(x => x.GigId).Select(g => g.First()).OrderBy(x => x.CreatedAt);
        foreach (var category in latest.GroupBy(x => x.Kind))
        {
          var change = category.First();
          bookingInboxMessageRepository.Add(new BookingInboxMessage
          {
            UserId = change.UserId,
            VenueId = change.VenueId,
            GigId = change.GigId,
            BookingId = change.ReservationId,
            Kind = change.Kind,
            PerformanceVersion = change.Version,
            DeliveredAt = now
          });
        }
        return true;
      }, ct);
    }
  }

  private static BookingNotification Notification(BookingInboxMessage x) => new(x.Id, x.VenueId, x.GigId,
    x.BookingId, x.Kind, x.PerformanceVersion, x.DeliveredAt, x.ReadAt);

  public async Task<BookingNotification[]> Inbox(CancellationToken ct)
  {
    RequireCustomer();
    await DeliverPendingNotifications(current.UserId, ct);
    var rows = await bookingInboxMessageRepository.Query().AsNoTracking().Where(x => x.UserId == current.UserId)
      .OrderByDescending(x => x.DeliveredAt).ThenBy(x => x.Id).Take(200).ToArrayAsync(ct);
    return rows.Select(Notification).ToArray();
  }

  public async Task<BookingNotification> MarkRead(Guid messageId, CancellationToken ct)
  {
    RequireCustomer();
    var rows = bookingInboxMessageRepository.Query().Where(x => x.Id == messageId && x.UserId == current.UserId);
    await commerceRepository.MarkNotificationReadAsync(current.UserId, messageId, Now, ct);
    return Notification(Found(await rows.AsNoTracking().SingleOrDefaultAsync(ct)));
  }
}
