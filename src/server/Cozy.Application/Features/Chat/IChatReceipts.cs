namespace Cozy.Application.Features.Chat;

using Cozy.Contracts.Features.Chat;

public sealed record ReceiptRows(long EligibleCount, long ReadCount, ReceiptMemberDto[] Members);

public interface IChatReceipts
{
  Task<Result<ReadReceiptDto>> MarkAsync(Guid room, UserId actor, long sequence, CancellationToken cancellationToken);
  Task<ReceiptRows> GetAsync(Guid room, long sequence, Guid? afterUser, int take, CancellationToken cancellationToken);
  Task<bool> ExistsAsync(Guid room, long sequence, CancellationToken ct);
}
