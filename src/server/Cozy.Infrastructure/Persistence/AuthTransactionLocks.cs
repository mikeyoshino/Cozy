namespace Cozy.Infrastructure.Persistence;

public sealed class AuthTransactionLocks(CozyDbContext db)
{
  public Task LockAsync(string identityKey, CancellationToken cancellationToken)
  {
    if (db.Database.CurrentTransaction is null)
      throw new InvalidOperationException("Authentication locks require an active unit-of-work transaction.");
    return db.Database.ExecuteSqlInterpolatedAsync(
      $"SELECT pg_advisory_xact_lock(hashtextextended({identityKey}, 20261126))", cancellationToken);
  }
}
