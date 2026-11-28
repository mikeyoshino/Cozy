namespace Cozy.Application.Features.Chat.StartDirect;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.StartDirect;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Chat;

public sealed class StartDirectHandler(IUnitOfWork unitOfWork, ICurrentUser caller, ISocialTransactionLocks locks)
  : IRequestHandler<StartDirectCommand, Result<ConversationDto>>
{
  public Task<Result<ConversationDto>> Handle(StartDirectCommand command, CancellationToken cancellationToken)
  {
    if (!caller.IsAuthenticated || caller.UserId == Guid.Empty)
      return Task.FromResult<Result<ConversationDto>>(ApiError.From(CommonErrorCode.Unauthorized));
    var actor = new UserId(caller.UserId);
    if (command.RecipientId == Guid.Empty || command.RecipientId == actor.Value)
      return Task.FromResult<Result<ConversationDto>>(ApiError.From(CommonErrorCode.ValidationFailed));
    var recipient = new UserId(command.RecipientId);
    var (low, high) = Conversation.CanonicalPair(actor, recipient);
    return unitOfWork.ExecuteInTransactionAsync<Result<ConversationDto>>(async () =>
    {
      await locks.LockAsync(ChatResources.Pair(low, high), cancellationToken);
      var users = unitOfWork.Repository<User>();
      var own = await users.FindByKeyAsync([actor], cancellationToken);
      var other = await users.FindByKeyAsync([recipient], cancellationToken);
      if (own is null || other is null)
        return ApiError.From(IdentityErrorCode.UserNotFound);
      if (own.SocialRestricted || other.SocialRestricted) return ApiError.From(CommonErrorCode.Forbidden);
      var blocks = await unitOfWork.Repository<UserBlock>().FindAsync(
        block => (block.BlockerId == actor && block.BlockedId == recipient) ||
          (block.BlockerId == recipient && block.BlockedId == actor), cancellationToken);
      if (blocks is not null)
        return ApiError.From(ChatErrorCode.Blocked);
      var rooms = unitOfWork.Repository<Conversation>();
      var room = await rooms.FindAsync(
        value => value.Kind == ConversationKind.Direct && value.DirectLowUserId == low && value.DirectHighUserId == high, cancellationToken);
      if (room is null)
      {
        room = Conversation.Direct(actor, recipient);
        rooms.Add(room);
        var members = unitOfWork.Repository<ConversationMember>();
        members.Add(ConversationMember.Join(room.Id, actor, 0));
        members.Add(ConversationMember.Join(room.Id, recipient, 0));
        await unitOfWork.SaveChangesAsync(cancellationToken);
      }
      var member = await unitOfWork.Repository<ConversationMember>().FindByKeyAsync([room.Id, actor], cancellationToken);
      if (member is not { Active: true })
        return ApiError.From(ChatErrorCode.ConversationNotFound);
      return new ConversationDto(room.Id, room.Kind.ToString(), room.Consent.ToString(), other.DisplayName,
        room.LastSequence, member.ReadSequence, room.Version, OtherUserId: recipient.Value);
    }, cancellationToken, result => result.IsSuccess);
  }
}
