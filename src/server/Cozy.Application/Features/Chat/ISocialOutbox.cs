namespace Cozy.Application.Features.Chat;

using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;

public sealed record SocialDispatch(Guid Id, Guid LeaseId, Guid RoomId, ChatOutboxKind Kind, long Sequence,
  long Version, Guid? TargetUserId, Guid? RecipientCursor, int Attempts, string? TraceParent);
public interface ISocialOutbox
{
  Task<SocialDispatch[]> ClaimAsync(bool receipts, CancellationToken ct);
  Task<Guid[]> RecipientsAsync(SocialDispatch dispatch, Guid? after, int take, CancellationToken ct);
  Task<bool> CheckpointAsync(SocialDispatch dispatch, Guid after, CancellationToken ct);
  Task CompleteAsync(SocialDispatch dispatch, CancellationToken ct);
  Task FailAsync(SocialDispatch dispatch, CancellationToken ct);
}
public interface ISocialNotifier
{
  Task NotifyAsync(Guid[] users, SocialInvalidation change, CancellationToken ct);
}
