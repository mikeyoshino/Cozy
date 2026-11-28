namespace Cozy.Application.Features.Chat.SendMessage;

using Cozy.Application.Common.Diagnostics;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.SendMessage;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Chat;

public sealed class SendMessageHandler(
  IUnitOfWork unitOfWork, ICurrentUser caller, ISocialTransactionLocks locks, IConversationRouting routing,
  IConversationAccess access, IAttachmentAccess attachments, ISocialWriteQuota quota, TimeProvider clock)
  : IRequestHandler<SendMessageCommand, Result<MessageDto>>
{
  public async Task<Result<MessageDto>> Handle(SendMessageCommand command, CancellationToken cancellationToken)
  {
    using var observation = CozyDiagnostics.StartSocial(CozyDiagnostics.SocialOperation.ChatCommit, cancellationToken);
    observation.Outcome = "rejected";
    if (!caller.IsAuthenticated || caller.UserId == Guid.Empty)
      return ApiError.From(CommonErrorCode.Unauthorized);
    var actor = new UserId(caller.UserId);
    var text = ChatPayload.Normalize(command.Text);
    var hash = ChatPayload.Hash(text, command.AttachmentId);
    // This port reads immutable routing fields without tracking. The first tracked room read is after its locks.
    var route = await routing.FindAsync(command.ConversationId, cancellationToken);
    if (route is null)
      return ApiError.From(ChatErrorCode.ConversationNotFound);
    observation.Outcome = CozyDiagnostics.Error;
    var result = await unitOfWork.ExecuteInTransactionAsync<Result<MessageDto>>(async () =>
    {
      await locks.LockAsync($"dedup:{actor.Value:N}:{command.ClientMessageId:N}", cancellationToken);
      await locks.LockAsync(ChatResources.Route(route), cancellationToken);
      await locks.LockAsync($"conversation:{route.Id:N}", cancellationToken);
      var room = await unitOfWork.Repository<Conversation>().FindByKeyAsync([route.Id], cancellationToken);
      if (room is null)
        return ApiError.From(ChatErrorCode.ConversationNotFound);
      var denied = await access.CheckAsync(room, actor, ConversationPermission.History, cancellationToken);
      if (denied is not null) return denied;
      var messages = unitOfWork.Repository<ChatMessage>();
      var saved = await messages.FindAsync(value => value.SenderId == actor && value.ClientMessageId == command.ClientMessageId, cancellationToken);
      if (saved is not null)
        return saved.ConversationId == room.Id && saved.PayloadHash == hash
          ? ChatPayload.Dto(saved) : ApiError.From(ChatErrorCode.IdempotencyConflict);
      denied = await access.CheckAsync(room, actor, ConversationPermission.Send, cancellationToken);
      if (denied is not null) return denied;
      var intro = room.Kind == ConversationKind.Direct && room.Consent == DirectConsent.Empty;
      if (room.Kind == ConversationKind.Direct)
      {
        try
        {
          room.ApplyDirectSend(actor, command.AttachmentId is not null);
        }
        catch (DomainException exception) when (exception.Code is "chat_intro_waiting" or "chat_intro_text_only")
        {
          return ApiError.From(exception.Code == "chat_intro_waiting"
            ? ChatErrorCode.IntroductionWaiting : ChatErrorCode.IntroductionTextOnly);
        }
      }
      ChatAttachment? attachment = null;
      if (command.AttachmentId is { } attachmentId)
      {
        await locks.LockAsync($"attachment:{attachmentId:N}", cancellationToken);
        denied = await access.CheckAsync(room, actor, ConversationPermission.Attachment, cancellationToken);
        if (denied is not null) return denied;
        attachment = await attachments.ReadyOwnedAsync(attachmentId, room.Id, actor, cancellationToken);
        if (attachment is null) return ApiError.From(ChatErrorCode.AttachmentUnavailable);
      }
      var now = clock.GetUtcNow();
      var reservation = await quota.ReserveAsync(actor, SocialWriteOperation.Send, now, cancellationToken);
      if (reservation.Granted && intro)
        reservation = await quota.ReserveAsync(actor, SocialWriteOperation.Intro, now, cancellationToken);
      if (!reservation.Granted)
        return ApiError.From(CommonErrorCode.TooManyRequests) with { RetryAfterSeconds = reservation.RetryAfterSeconds };
      var message = ChatMessage.Saved(room.Id, actor, command.ClientMessageId, room.AllocateSequence(),
        now, text, command.AttachmentId, hash);
      messages.Add(message);
      if (attachment is not null)
        await attachments.BindAsync(attachment, message, cancellationToken);
      unitOfWork.Repository<ChatOutbox>().Add(ChatOutbox.MessageSaved(message, MediaTraceContext.FormatCurrent()));
      await unitOfWork.SaveChangesAsync(cancellationToken);
      return ChatPayload.Dto(message);
    }, cancellationToken, result => result.IsSuccess);
    observation.Outcome = result.IsSuccess ? "saved" : "rejected";
    return result;
  }
}
