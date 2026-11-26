namespace Cozy.Application.Abstractions;

public interface IFeedTransactionLocks
{
  Task LockAsync(string resource, CancellationToken ct);
}
