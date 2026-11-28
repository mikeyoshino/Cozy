namespace Cozy.Infrastructure.Persistence;

public sealed class PostgresSocialTransactionLocks(CozyDbContext db) : ISocialTransactionLocks
{
  public Task LockProfileAsync(Guid userId, CancellationToken cancellationToken) =>
    LockAsync($"profile:{userId:N}", cancellationToken);

  public Task LockAsync(string resource, CancellationToken cancellationToken)
  {
    if (db.Database.CurrentTransaction is null)
      throw new InvalidOperationException("Social locks require an active unit-of-work transaction.");
    return db.Database.ExecuteSqlInterpolatedAsync(
      $"SELECT pg_advisory_xact_lock(hashtextextended({resource}, 20261127))", cancellationToken);
  }
}
