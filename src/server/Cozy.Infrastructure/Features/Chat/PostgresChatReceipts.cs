namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Chat;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Persistence;
using Npgsql;

public sealed class PostgresChatReceipts(CozyDbContext db, IConversationAccess access, TimeProvider clock) : IChatReceipts
{
  public Task<bool> ExistsAsync(Guid room, long sequence, CancellationToken ct) =>
    db.ChatMessages.AsNoTracking().AnyAsync(x => x.ConversationId == room && x.Sequence == sequence, ct);
  public Task<Result<ReadReceiptDto>> MarkAsync(Guid room, UserId actor, long sequence, CancellationToken cancellationToken) =>
    db.ExecuteInTransactionAsync<Result<ReadReceiptDto>>(async () =>
    {
      // A reader serializes only its own cursor, not a room's other readers or message writers.
      var member = await db.ConversationMembers.FromSqlInterpolated(
        $"SELECT * FROM conversation_members WHERE conversation_id = {room} AND user_id = {actor.Value} FOR UPDATE")
        .SingleOrDefaultAsync(cancellationToken);
      if (member is null || !member.Active) return ApiError.From(ChatErrorCode.ConversationNotFound);
      var conversation = await db.Conversations.AsNoTracking().SingleAsync(x => x.Id == room, cancellationToken);
      var denied = await access.CheckAsync(conversation, actor, ConversationPermission.History, cancellationToken);
      if (denied is not null) return denied;
      if (sequence <= member.JoinedAtSequence || sequence > conversation.LastSequence ||
          !await db.ChatMessages.AsNoTracking().AnyAsync(x => x.ConversationId == room && x.Sequence == sequence, cancellationToken))
        return ApiError.From(ChatErrorCode.ReadSequenceInvalid);
      if (member.MarkRead(sequence))
      {
        db.ChatOutbox.Add(ChatOutbox.ReceiptsChanged(room, actor, member.ReadSequence, clock.GetUtcNow(), MediaTraceContext.FormatCurrent()));
        await db.SaveChangesAsync(cancellationToken);
      }
      return new ReadReceiptDto(room, member.ReadSequence);
    }, cancellationToken, result => result.IsSuccess);

  public async Task<ReceiptRows> GetAsync(Guid room, long sequence, Guid? afterUser, int take, CancellationToken cancellationToken)
  {
    var sender = await db.ChatMessages.AsNoTracking().Where(x => x.ConversationId == room && x.Sequence == sequence)
      .Select(x => x.SenderId).SingleAsync(cancellationToken);
    var rows = await db.Database.SqlQueryRaw<ReceiptProjection>(
      """
      WITH eligible AS MATERIALIZED (
        SELECT m.user_id, m.read_sequence FROM conversation_members m
        WHERE m.conversation_id = @room AND m.active AND m.joined_at_sequence < @sequence AND m.user_id <> @sender
      ), counts AS (SELECT count(*) AS eligible_count, count(*) FILTER (WHERE read_sequence >= @sequence) AS read_count FROM eligible),
      page AS (SELECT * FROM eligible WHERE NOT @after OR user_id > @user ORDER BY user_id LIMIT @take)
      SELECT c.eligible_count AS "EligibleCount", c.read_count AS "ReadCount", p.user_id AS "UserId",
        p.read_sequence AS "ReadSequence", u.display_name AS "DisplayName"
      FROM counts c LEFT JOIN page p ON true LEFT JOIN users u ON u.id = p.user_id ORDER BY p.user_id
      """, new NpgsqlParameter("room", room), new NpgsqlParameter("sequence", sequence),
      new NpgsqlParameter("sender", sender.Value), new NpgsqlParameter("after", afterUser is not null),
      new NpgsqlParameter("user", afterUser ?? Guid.Empty), new NpgsqlParameter("take", take)).ToArrayAsync(cancellationToken);
    return new(rows[0].EligibleCount, rows[0].ReadCount,
      rows.Where(x => x.UserId is not null).Select(x => new ReceiptMemberDto(x.UserId!.Value, x.ReadSequence!.Value, x.DisplayName ?? "")).ToArray());
  }

  private sealed class ReceiptProjection
  {
    public long EligibleCount { get; set; }
    public long ReadCount { get; set; }
    public Guid? UserId { get; set; }
    public long? ReadSequence { get; set; }
    public string? DisplayName { get; set; }
  }
}
