namespace Cozy.Application.Abstractions;

public interface ISocialTransactionLocks
{
  Task LockAsync(string resource, CancellationToken cancellationToken);
  Task LockProfileAsync(Guid userId, CancellationToken cancellationToken);
}
