namespace Cozy.Application.Features.Chat.GetConversation;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.GetConversation;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Parties;

public sealed class GetConversationHandler(ICurrentUser caller, IUnitOfWork work, IChatHistoryQuery history)
  : IRequestHandler<GetConversationQuery, Result<ConversationDto>>
{
  public async Task<Result<ConversationDto>> Handle(GetConversationQuery query, CancellationToken ct)
  {
    if (!caller.IsAuthenticated || caller.UserId == Guid.Empty) return ApiError.From(CommonErrorCode.Unauthorized);
    var actor = new UserId(caller.UserId);
    var snapshot = await history.SnapshotAsync(query.ConversationId, actor, ct);
    if (!snapshot.IsSuccess) return snapshot.Error!;
    var room = (await work.Repository<Conversation>().FindByKeyAsync([query.ConversationId], ct))!;
    var member = (await work.Repository<ConversationMember>().FindByKeyAsync([room.Id, actor], ct))!;
    var other = room.Kind == ConversationKind.Direct ? actor == room.DirectLowUserId ? room.DirectHighUserId : room.DirectLowUserId : null;
    var title = room.PartyId is { } party ? (await work.Repository<Party>().FindByKeyAsync([party], ct))!.Name :
      (await work.Repository<User>().FindByKeyAsync([other!.Value], ct))!.DisplayName;
    var denied = await history.RecheckAsync(snapshot.Value!, actor, ct);
    if (denied is not null) return denied;
    return new ConversationDto(room.Id, room.Kind.ToString(), room.Consent.ToString(), title, room.LastSequence,
      member.ReadSequence, room.Version, OtherUserId: other?.Value);
  }
}
