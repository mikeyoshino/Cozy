namespace Cozy.Infrastructure.Persistence;

public sealed class PostgresFeedTransactionLocks(CozyDbContext db) : IFeedTransactionLocks
{
  public Task LockAsync(string resource, CancellationToken ct)
  {
    return db.Database.ExecuteSqlInterpolatedAsync(
      $"SELECT pg_advisory_xact_lock(hashtextextended({resource}, 104))", ct);
  }
}
