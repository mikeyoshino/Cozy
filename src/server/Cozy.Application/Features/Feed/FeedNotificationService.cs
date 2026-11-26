namespace Cozy.Application.Features.Feed;

using Cozy.Contracts.Features.Feed.V2;
using Cozy.Domain.Features.Media;
using System.Text.Json;

public sealed partial class FeedService
{
  public async Task<NotificationPage> Notifications(string? cursor, int limit, CancellationToken ct)
  {
    var actor = Actor;
    // Fence against an in-flight social transaction before defining this snapshot.
    // Later arrivals must remain unread when the client marks this snapshot read.
    var cutoff = await db.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync("feed-social", ct);
      return DateTimeOffset.UtcNow;
    }, ct);
    var notifications = Query<FeedNotification>().Where(x => x.RecipientId == actor && x.CreatedAt <= cutoff);
    var unreadCount = await notifications.CountAsync(x => x.ReadAt == null, ct);
    var page = await QueryPage(notifications, x => x.CreatedAt, x => x.Id, x => x.Id,
      key => key, "notifications:" + actor, cursor, limit, ct);
    var result = new List<NotificationDetails>();
    foreach (var n in page.Items)
    {
      var available = true;
      if (n.PostId is { } id)
      {
        try
        {
          await PostAsync(id, ct);
        }
        catch (FeedException)
        {
          available = false;
        }
      }
      result.Add(new(n.Id, await Profile(n.ActorId, ct), n.Kind, n.PostId, n.CommentId, n.CreatedAt, n.ReadAt, available));
    }
    return new(result, page.NextCursor, page.HasMore, unreadCount, cutoff);
  }

  public Task<object> Read(Guid id, CancellationToken ct) => Write<object>(async () =>
  {
    var actor = Actor;
    var n = await Query<FeedNotification>().SingleOrDefaultAsync(x => x.Id == id && x.RecipientId == actor, ct) ?? throw new FeedException("Notification unavailable.", 404);
    n.ReadAt ??= DateTimeOffset.UtcNow;
    await db.SaveChangesAsync(ct);
    return new
    {
      n.ReadAt,
      UnreadCount = await Query<FeedNotification>().CountAsync(x => x.RecipientId == actor && x.ReadAt == null, ct)
    }
   ;
  }, ct);

  public Task<object> ReadAll(ReadAllInput request, CancellationToken ct) => Write<object>(async () =>
  {
    if (request.Through > DateTimeOffset.UtcNow)
    {
      throw new FeedException("Read cutoff cannot be in the future.");
    }
    var actor = Actor;
    var rows = await Query<FeedNotification>().Where(x => x.RecipientId == actor && x.ReadAt == null && x.CreatedAt <= request.Through).ToListAsync(ct);
    foreach (var n in rows)
    {
      n.ReadAt = DateTimeOffset.UtcNow;
    }
    await db.SaveChangesAsync(ct);
    return new
    {
      UpdatedCount = rows.Count,
      UnreadCount = await Query<FeedNotification>().CountAsync(x => x.RecipientId == actor && x.ReadAt == null, ct)
    }
   ;
  }, ct);

}
