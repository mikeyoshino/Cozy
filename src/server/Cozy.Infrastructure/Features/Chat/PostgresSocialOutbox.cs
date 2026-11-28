namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Application.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Persistence;
using Npgsql;
using Cozy.Application.Common.Diagnostics;

public sealed class PostgresSocialOutbox(CozyDbContext db, TimeProvider clock) : ISocialOutbox
{
  public Task<SocialDispatch[]> ClaimAsync(bool receipts, CancellationToken ct) =>
    receipts ? ClaimReceipts(ct) : db.ExecuteInTransactionAsync(async () =>
    {
      var now = clock.GetUtcNow();
      var token = Guid.NewGuid();
      var ids = await db.Database.SqlQueryRaw<Guid>(
        """
        WITH candidates AS (
          SELECT id FROM chat_outbox WHERE kind <> 1 AND published_at IS NULL AND terminal_code IS NULL
            AND next_attempt_at <= @now AND (lease_until IS NULL OR lease_until <= @now)
          ORDER BY created_at, id FOR UPDATE SKIP LOCKED LIMIT 16
        )
        UPDATE chat_outbox o SET lease_id = @token, lease_until = @until, attempts = attempts + 1
        FROM candidates c WHERE o.id = c.id RETURNING o.id AS "Value"
        """, new NpgsqlParameter("now", now), new NpgsqlParameter("token", token),
        new NpgsqlParameter("until", now.AddSeconds(30))).ToArrayAsync(ct);
      var rows = await (from o in db.ChatOutbox.AsNoTracking() join r in db.Conversations.AsNoTracking() on o.ConversationId equals r.Id
                        where ids.Contains(o.Id)
                        select new { Outbox = o, r.Version }).ToArrayAsync(ct);
      return rows.Select(x => Dispatch(x.Outbox, x.Version)).ToArray();
    }, ct);

  private Task<SocialDispatch[]> ClaimReceipts(CancellationToken ct) => db.ExecuteInTransactionAsync(async () =>
  {
    var now = clock.GetUtcNow();
    var rooms = await db.ChatOutbox.AsNoTracking().Where(x => x.Kind == ChatOutboxKind.ReceiptsChanged &&
      x.PublishedAt == null && x.TerminalCode == null && x.NextAttemptAt <= now && (x.LeaseUntil == null || x.LeaseUntil <= now))
      .GroupBy(x => x.ConversationId).OrderBy(x => x.Min(o => o.CreatedAt)).Select(x => x.Key).Take(8).ToArrayAsync(ct);
    var result = new List<SocialDispatch>();
    foreach (var room in rooms)
    {
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"INSERT INTO conversation_receipt_leases (conversation_id, next_allowed_at) VALUES ({room}, {now}) ON CONFLICT DO NOTHING", ct);
      var locked = await db.Database.SqlQueryRaw<Guid>(
        """
        SELECT conversation_id AS "Value" FROM conversation_receipt_leases
        WHERE conversation_id = @room AND next_allowed_at <= @now AND (lease_until IS NULL OR lease_until <= @now)
        FOR UPDATE SKIP LOCKED
        """, new NpgsqlParameter("room", room), new NpgsqlParameter("now", now)).ToArrayAsync(ct);
      if (locked.Length == 0) continue;
      var token = Guid.NewGuid();
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE conversation_receipt_leases SET lease_id = {token}, lease_until = {now.AddSeconds(30)}, next_allowed_at = {now.AddSeconds(1)}, recipient_cursor = NULL WHERE conversation_id = {room}", ct);
      var ids = await db.Database.SqlQueryRaw<Guid>(
        """
        WITH candidates AS (
          SELECT id FROM chat_outbox WHERE conversation_id = @room AND kind = 1 AND published_at IS NULL AND terminal_code IS NULL
            AND next_attempt_at <= @now AND (lease_until IS NULL OR lease_until <= @now)
          ORDER BY created_at, id FOR UPDATE SKIP LOCKED LIMIT 512
        )
        UPDATE chat_outbox o SET lease_id = @token, lease_until = @until, attempts = attempts + 1, recipient_cursor = NULL
        FROM candidates c WHERE o.id = c.id RETURNING o.id AS "Value"
        """, new NpgsqlParameter("room", room), new NpgsqlParameter("now", now), new NpgsqlParameter("token", token),
        new NpgsqlParameter("until", now.AddSeconds(30))).ToArrayAsync(ct);
      if (ids.Length == 0) continue;
      var high = await db.Conversations.AsNoTracking().SingleAsync(x => x.Id == room, ct);
      var trace = await db.ChatOutbox.AsNoTracking().Where(x => x.LeaseId == token).OrderBy(x => x.CreatedAt).Select(x => x.TraceParent).FirstOrDefaultAsync(ct);
      result.Add(new(room, token, room, ChatOutboxKind.ReceiptsChanged, high.LastSequence, high.Version, null, null, 1, trace));
    }
    return result.ToArray();
  }, ct);

  public async Task<Guid[]> RecipientsAsync(SocialDispatch dispatch, Guid? after, int take, CancellationToken ct)
  {
    if (dispatch.Kind == ChatOutboxKind.AccessRevoked) return after is null ? [dispatch.TargetUserId!.Value] : [];
    var now = clock.GetUtcNow();
    var valid = dispatch.Kind == ChatOutboxKind.ReceiptsChanged
      ? await db.ConversationReceiptLeases.AsNoTracking().AnyAsync(x => x.ConversationId == dispatch.RoomId && x.LeaseId == dispatch.LeaseId && x.LeaseUntil > now, ct)
      : await db.ChatOutbox.AsNoTracking().AnyAsync(x => x.Id == dispatch.Id && x.LeaseId == dispatch.LeaseId && x.LeaseUntil > now, ct);
    if (!valid) return [];
    return await db.Database.SqlQueryRaw<Guid>(
      """
      SELECT m.user_id AS "Value" FROM conversation_members m JOIN conversations r ON r.id = m.conversation_id
      WHERE m.conversation_id = @room AND m.active AND m.joined_at_sequence < @sequence
        AND (NOT @after OR m.user_id > @user)
        AND (r.kind = 1 OR NOT EXISTS (SELECT 1 FROM user_blocks b WHERE
          (b.blocker_id = r.direct_low_user_id AND b.blocked_id = r.direct_high_user_id) OR
          (b.blocker_id = r.direct_high_user_id AND b.blocked_id = r.direct_low_user_id)))
      ORDER BY m.user_id LIMIT @take
      """, new NpgsqlParameter("room", dispatch.RoomId), new NpgsqlParameter("sequence", dispatch.Sequence),
      new NpgsqlParameter("after", after is not null), new NpgsqlParameter("user", after ?? Guid.Empty),
      new NpgsqlParameter("take", take)).ToArrayAsync(ct);
  }

  public async Task<bool> CheckpointAsync(SocialDispatch dispatch, Guid after, CancellationToken ct)
  {
    var now = clock.GetUtcNow();
    var count = dispatch.Kind == ChatOutboxKind.ReceiptsChanged
      ? await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE conversation_receipt_leases SET recipient_cursor = {after}, lease_until = {now.AddSeconds(30)} WHERE conversation_id = {dispatch.RoomId} AND lease_id = {dispatch.LeaseId} AND lease_until > {now}", ct)
      : await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE chat_outbox SET recipient_cursor = {after}, lease_until = {now.AddSeconds(30)} WHERE id = {dispatch.Id} AND lease_id = {dispatch.LeaseId} AND lease_until > {now}", ct);
    if (count > 0 && dispatch.Kind == ChatOutboxKind.ReceiptsChanged)
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE chat_outbox SET lease_until = {now.AddSeconds(30)} WHERE conversation_id = {dispatch.RoomId} AND lease_id = {dispatch.LeaseId} AND kind = 1 AND published_at IS NULL", ct);
    return count > 0;
  }

  public Task CompleteAsync(SocialDispatch dispatch, CancellationToken ct) => db.ExecuteInTransactionAsync(async () =>
  {
    var now = clock.GetUtcNow();
    if (dispatch.Kind == ChatOutboxKind.ReceiptsChanged)
    {
      var count = await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE conversation_receipt_leases SET lease_id = NULL, lease_until = NULL, next_allowed_at = {now.AddSeconds(1)} WHERE conversation_id = {dispatch.RoomId} AND lease_id = {dispatch.LeaseId} AND lease_until > {now}", ct);
      if (count == 0) return false;
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE chat_outbox SET published_at = {now}, lease_id = NULL, lease_until = NULL WHERE conversation_id = {dispatch.RoomId} AND lease_id = {dispatch.LeaseId} AND kind = 1 AND published_at IS NULL", ct);
    }
    else
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE chat_outbox SET published_at = {now}, lease_id = NULL, lease_until = NULL WHERE id = {dispatch.Id} AND lease_id = {dispatch.LeaseId} AND lease_until > {now}", ct);
    return true;
  }, ct);

  public Task FailAsync(SocialDispatch dispatch, CancellationToken ct) => db.ExecuteInTransactionAsync(async () =>
  {
    var retry = clock.GetUtcNow().AddSeconds(Math.Min(300, Math.Pow(2, Math.Min(dispatch.Attempts, 8))));
    if (dispatch.Kind == ChatOutboxKind.ReceiptsChanged)
    {
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE chat_outbox SET lease_id = NULL, lease_until = NULL, next_attempt_at = {retry}, terminal_code = CASE WHEN attempts >= 20 THEN 'fanout_retry_exhausted' ELSE NULL END WHERE conversation_id = {dispatch.RoomId} AND kind = 1 AND lease_id = {dispatch.LeaseId} AND published_at IS NULL", ct);
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE conversation_receipt_leases SET lease_id = NULL, lease_until = NULL, next_allowed_at = {retry} WHERE conversation_id = {dispatch.RoomId} AND lease_id = {dispatch.LeaseId}", ct);
    }
    else
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE chat_outbox SET lease_id = NULL, lease_until = NULL, next_attempt_at = {retry}, terminal_code = CASE WHEN attempts >= 20 THEN 'fanout_retry_exhausted' ELSE NULL END WHERE id = {dispatch.Id} AND lease_id = {dispatch.LeaseId} AND published_at IS NULL", ct);
    return true;
  }, ct);

  private static SocialDispatch Dispatch(ChatOutbox row, long version) =>
    new(row.Id, row.LeaseId!.Value, row.ConversationId, row.Kind, row.Sequence, version, row.TargetUserId?.Value,
      row.RecipientCursor?.Value, row.Attempts, row.TraceParent);
}
