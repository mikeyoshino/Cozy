namespace Cozy.Infrastructure.Persistence;

/// <summary>Schedule and inventory writers use the same venue key. Payment references use a separate key space.</summary>
public sealed class PostgresTransactionLocks(CozyDbContext db) : ITransactionLocks
{
  public Task LockVenueAsync(Guid venueId, CancellationToken ct) =>
    db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({venueId.ToString()}, 0))", ct);

  public Task LockArtistCatalogAsync(CancellationToken ct) =>
    db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('cozy-artist-review', 0))", ct);

  public Task LockPaymentAsync(string transactionId, CancellationToken ct) =>
    db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({transactionId}, 75))", ct);
}
