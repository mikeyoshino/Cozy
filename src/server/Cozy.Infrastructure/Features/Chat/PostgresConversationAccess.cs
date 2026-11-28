namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Application.Features.Chat;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Persistence;

public sealed class PostgresConversationAccess(CozyDbContext db) : IConversationAccess
{
  public async Task<ApiError?> CheckAsync(
    Conversation room, UserId actor, ConversationPermission permission, CancellationToken cancellationToken)
  {
    if (permission != ConversationPermission.History && await db.Users.AsNoTracking().AnyAsync(x => x.Id == actor && x.SocialRestricted, cancellationToken))
      return ApiError.From(CommonErrorCode.Forbidden);
    if (!await db.ConversationMembers.AsNoTracking().AnyAsync(
        member => member.ConversationId == room.Id && member.UserId == actor && member.Active, cancellationToken))
      return ApiError.From(ChatErrorCode.ConversationNotFound);
    if (room.Kind != ConversationKind.Direct) return null;
    if (actor != room.DirectLowUserId && actor != room.DirectHighUserId)
      return ApiError.From(ChatErrorCode.ConversationNotFound);
    var low = room.DirectLowUserId!.Value;
    var high = room.DirectHighUserId!.Value;
    if (await db.UserBlocks.AsNoTracking().AnyAsync(block =>
        (block.BlockerId == low && block.BlockedId == high) ||
        (block.BlockerId == high && block.BlockedId == low), cancellationToken))
      return ApiError.From(ChatErrorCode.Blocked);
    if (permission != ConversationPermission.History)
    {
      var other = actor == low ? high : low;
      if (!await db.ConversationMembers.AsNoTracking().AnyAsync(
          member => member.ConversationId == room.Id && member.UserId == other && member.Active, cancellationToken))
        return ApiError.From(ChatErrorCode.ConversationNotFound);
    }
    if (permission == ConversationPermission.Attachment && room.Consent != DirectConsent.Accepted)
      return ApiError.From(ChatErrorCode.IntroductionTextOnly);
    return null;
  }
}
