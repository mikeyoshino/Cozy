namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Chat.Safety;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.Safety;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Persistence;

public sealed class PostgresSocialSafety(CozyDbContext db, ISocialTransactionLocks locks, TimeProvider clock) : ISocialSafety
{
  public Task<Result<OperationReceipt>> BlockAsync(UserId actor, Guid targetId, CancellationToken ct) =>
    db.ExecuteInTransactionAsync<Result<OperationReceipt>>(async () =>
    {
      var target = new UserId(targetId);
      if (actor == target || targetId == Guid.Empty) return ApiError.From(CommonErrorCode.ValidationFailed);
      var (low, high) = Conversation.CanonicalPair(actor, target);
      await locks.LockProfileAsync(low.Value, ct);
      await locks.LockProfileAsync(high.Value, ct);
      await locks.LockAsync($"direct:{low.Value:N}:{high.Value:N}", ct);
      if (!await db.Users.AnyAsync(x => x.Id == target, ct)) return ApiError.From(CommonErrorCode.ValidationFailed);
      var exists = await db.UserBlocks.AnyAsync(x => x.BlockerId == actor && x.BlockedId == target, ct);
      if (!exists) db.UserBlocks.Add(UserBlock.Create(actor, target));
      var room = await db.Conversations.SingleOrDefaultAsync(x => x.DirectLowUserId == low && x.DirectHighUserId == high, ct);
      if (room is not null)
      {
        await locks.LockAsync($"conversation:{room.Id:N}", ct);
        var members = await db.ConversationMembers.FromSqlInterpolated(
          $"SELECT * FROM conversation_members WHERE conversation_id = {room.Id} ORDER BY user_id FOR UPDATE").ToArrayAsync(ct);
        foreach (var member in members.Where(x => x.Active))
        {
          member.Revoke();
          db.ChatOutbox.Add(ChatOutbox.AccessRevoked(room.Id, member.UserId, room.LastSequence, clock.GetUtcNow(), MediaTraceContext.FormatCurrent()));
        }
      }
      await db.SaveChangesAsync(ct);
      return new OperationReceipt(!exists);
    }, ct, x => x.IsSuccess);

  public async Task<Result<ModerationReportDto>> ReportAsync(UserId actor, ReportUserCommand command, CancellationToken ct)
  {
    var target = new UserId(command.TargetUserId);
    if (actor == target || !await db.Users.AnyAsync(x => x.Id == target, ct)) return ApiError.From(CommonErrorCode.ValidationFailed);
    if (command.ConversationId is { } room)
    {
      var member = await db.ConversationMembers.AsNoTracking().SingleOrDefaultAsync(x => x.ConversationId == room && x.UserId == actor, ct);
      if (member is null) return ApiError.From(ChatErrorCode.ConversationNotFound);
      if (command.MessageId is { } message && !await db.ChatMessages.AsNoTracking().AnyAsync(x =>
          x.Id == message && x.ConversationId == room && x.SenderId == target && x.Sequence > member.JoinedAtSequence, ct))
        return ApiError.From(CommonErrorCode.ValidationFailed);
    }
    var report = SocialReport.Create(actor, target, command.ConversationId, command.MessageId, command.ReasonCode, command.Details, clock.GetUtcNow());
    db.Add(report);
    await db.SaveChangesAsync(ct);
    return Dto(report);
  }
  public static ModerationReportDto Dto(SocialReport r) => new(r.Id, r.ReporterId.Value, r.TargetUserId.Value,
    r.ConversationId, r.MessageId, r.ReasonCode, r.Details, r.State, r.AssignedAdminId?.Value, r.Version, r.CreatedAt);
}
