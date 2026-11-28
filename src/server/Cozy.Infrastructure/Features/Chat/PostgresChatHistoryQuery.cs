namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Application.Features.Chat;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Persistence;
using Npgsql;

public sealed class PostgresChatHistoryQuery(CozyDbContext db, IConversationAccess access) : IChatHistoryQuery
{
  public async Task<Result<ChatHistorySnapshot>> SnapshotAsync(Guid room, UserId actor, CancellationToken cancellationToken)
  {
    var state = await (
      from conversation in db.Conversations.AsNoTracking()
      join member in db.ConversationMembers.AsNoTracking() on conversation.Id equals member.ConversationId
      where conversation.Id == room && member.UserId == actor && member.Active
      select new { Conversation = conversation, member.Generation, member.JoinedAtSequence }
    ).SingleOrDefaultAsync(cancellationToken);
    if (state is null) return ApiError.From(ChatErrorCode.ConversationNotFound);
    var denied = await access.CheckAsync(state.Conversation, actor, ConversationPermission.History, cancellationToken);
    if (denied is not null) return denied;
    return new ChatHistorySnapshot(room, state.Generation, state.JoinedAtSequence, state.Conversation.LastSequence);
  }

  public async Task<MessageDto[]> MessagesAsync(
    ChatHistorySnapshot snapshot, long? before, long? after, int take, CancellationToken cancellationToken)
  {
    var messages = db.ChatMessages.AsNoTracking().Where(message =>
      message.ConversationId == snapshot.ConversationId && message.Sequence > snapshot.JoinedAtSequence &&
      message.Sequence <= snapshot.HighWaterSequence);
    if (before is not null) messages = messages.Where(message => message.Sequence < before.Value);
    if (after is not null) messages = messages.Where(message => message.Sequence > after.Value);
    var ordered = after is null ? messages.OrderByDescending(message => message.Sequence) : messages.OrderBy(message => message.Sequence);
    return await ordered.Take(take).Select(message => new MessageDto(message.Id, message.ConversationId,
      message.SenderId.Value, message.ClientMessageId, message.Sequence, message.SavedAt, message.Hidden ? "Message removed" : message.Text, message.Hidden ? null : message.AttachmentId,
      db.Users.Where(user => user.Id == message.SenderId).Select(user => user.DisplayName).FirstOrDefault()))
      .ToArrayAsync(cancellationToken);
  }

  public async Task<ApiError?> RecheckAsync(ChatHistorySnapshot snapshot, UserId actor, CancellationToken cancellationToken)
  {
    var current = await SnapshotAsync(snapshot.ConversationId, actor, cancellationToken);
    if (!current.IsSuccess) return current.Error;
    return current.Value!.Generation != snapshot.Generation || current.Value.JoinedAtSequence != snapshot.JoinedAtSequence
      ? ApiError.From(ChatErrorCode.ConversationNotFound) : null;
  }

  public async Task<ConversationListRow[]> ListAsync(
    UserId actor, string section, ConversationListKey? boundary, int take, CancellationToken cancellationToken)
  {
    var rows = await db.Database.SqlQueryRaw<ListProjection>(
      $"""
      WITH page AS MATERIALIZED (
        SELECT c.id, c.kind, c.consent, c.last_sequence, c.version, c.direct_low_user_id, c.direct_high_user_id,
          c.party_id, cm.read_sequence, cm.joined_at_sequence, cm.generation, latest.id AS message_id, latest.saved_at
        FROM conversation_members cm
        JOIN conversations c ON c.id = cm.conversation_id
        JOIN LATERAL (
          SELECT msg.id, msg.saved_at FROM chat_messages msg
          WHERE msg.conversation_id = c.id AND msg.sequence > cm.joined_at_sequence AND msg.sequence <= c.last_sequence
          ORDER BY msg.sequence DESC LIMIT 1
        ) latest ON true
        WHERE cm.user_id = @actor AND cm.active AND {Entitled} AND {InSection}
          AND (NOT @has_boundary OR (latest.saved_at, c.id) < (@saved_at, @room))
        ORDER BY latest.saved_at DESC, c.id DESC
        LIMIT @take
      )
      SELECT p.id AS "Id", p.kind AS "Kind", p.consent AS "Consent", p.last_sequence AS "LastSequence",
        p.version AS "Version", p.read_sequence AS "ReadSequence", p.generation AS "Generation",
        COALESCE(party.name, other.display_name, '') AS "Title", other.id AS "OtherUserId",
        p.saved_at AS "SavedAt", CASE WHEN message.hidden THEN 'Message removed' ELSE left(message.text, 160) END AS "Preview",
        NOT message.hidden AND message.attachment_id IS NOT NULL AS "HasAttachment", message.sender_id = @actor AS "IsOwn",
        (SELECT count(*) FROM chat_messages unread
          WHERE unread.conversation_id = p.id AND unread.sequence > greatest(p.read_sequence, p.joined_at_sequence)
            AND unread.sequence <= p.last_sequence AND unread.sender_id <> @actor) AS "UnreadCount"
      FROM page p
      JOIN chat_messages message ON message.id = p.message_id
      LEFT JOIN users other ON other.id = CASE WHEN p.direct_low_user_id = @actor THEN p.direct_high_user_id ELSE p.direct_low_user_id END
      LEFT JOIN parties party ON party.id = p.party_id
      ORDER BY p.saved_at DESC, p.id DESC
      """,
      new NpgsqlParameter("actor", actor.Value), new NpgsqlParameter("section", section),
      new NpgsqlParameter("has_boundary", boundary is not null),
      new NpgsqlParameter("saved_at", boundary?.SavedAt ?? DateTimeOffset.UnixEpoch),
      new NpgsqlParameter("room", boundary?.ConversationId ?? Guid.Empty), new NpgsqlParameter("take", take))
      .ToArrayAsync(cancellationToken);
    return rows.Select(row => new ConversationListRow(
      new ConversationDto(row.Id, ((ConversationKind)row.Kind).ToString(), ((DirectConsent)row.Consent).ToString(),
        row.Title, row.LastSequence, row.ReadSequence, row.Version, row.SavedAt, row.Preview,
        row.HasAttachment, row.IsOwn, row.UnreadCount, row.OtherUserId), row.Generation, new(row.SavedAt, row.Id))).ToArray();
  }

  public async Task<ConversationDto[]> RefilterAsync(
    UserId actor, string section, ConversationListRow[] rows, CancellationToken cancellationToken)
  {
    if (rows.Length == 0) return [];
    var permitted = await db.Database.SqlQueryRaw<MembershipProjection>(
      $"""
      SELECT c.id AS "Id", cm.generation AS "Generation"
      FROM conversation_members cm JOIN conversations c ON c.id = cm.conversation_id
      WHERE cm.user_id = @actor AND cm.active AND c.id = ANY(@rooms) AND {Entitled} AND {InSection}
      """, new NpgsqlParameter("actor", actor.Value), new NpgsqlParameter("section", section),
      new NpgsqlParameter("rooms", rows.Select(row => row.Conversation.Id).ToArray()))
      .ToArrayAsync(cancellationToken);
    var generations = permitted.ToDictionary(row => row.Id, row => row.Generation);
    return rows.Where(row => generations.TryGetValue(row.Conversation.Id, out var generation) && row.Generation == generation)
      .Select(row => row.Conversation).ToArray();
  }

  private const string Entitled = """
    (c.kind = 1 OR (c.kind = 0 AND @actor IN (c.direct_low_user_id, c.direct_high_user_id)
      AND NOT EXISTS (SELECT 1 FROM user_blocks b
        WHERE (b.blocker_id = c.direct_low_user_id AND b.blocked_id = c.direct_high_user_id)
          OR (b.blocker_id = c.direct_high_user_id AND b.blocked_id = c.direct_low_user_id))))
    """;
  private const string InSection = """
    ((@section = 'established' AND (c.kind = 1 OR c.consent = 2))
      OR (@section = 'incoming' AND c.kind = 0 AND c.consent = 1 AND c.initiator_id <> @actor)
      OR (@section = 'waiting' AND c.kind = 0 AND c.consent = 1 AND c.initiator_id = @actor))
    """;

  private sealed class ListProjection
  {
    public Guid Id { get; set; }
    public int Kind { get; set; }
    public int Consent { get; set; }
    public long LastSequence { get; set; }
    public long Version { get; set; }
    public long ReadSequence { get; set; }
    public long Generation { get; set; }
    public string Title { get; set; } = "";
    public Guid? OtherUserId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string? Preview { get; set; }
    public bool HasAttachment { get; set; }
    public bool IsOwn { get; set; }
    public long UnreadCount { get; set; }
  }
  private sealed class MembershipProjection
  {
    public Guid Id { get; set; }
    public long Generation { get; set; }
  }
}
