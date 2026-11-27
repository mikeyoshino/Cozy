namespace Cozy.Infrastructure.Features.Identity;

using Cozy.Infrastructure.Persistence;

internal static class AuthTransactions
{
  internal static Task<TResult> ExecuteAsync<TResult>(CozyDbContext db, AuthTransactionLocks locks, string identityKey,
    Func<Task<TResult>> operation, CancellationToken ct)
  {
    CompletedOperation<TResult>? previous = null;
    return db.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync(identityKey, ct);
      if (previous is not null)
      {
        // A lost commit acknowledgement must not replay consumption, attempts, or registration.
        // The identity lock waits for the earlier transaction before its xid status is inspected.
        var status = await db.Database.SqlQuery<string>(
          $"SELECT pg_xact_status({previous.TransactionId}::xid8) AS \"Value\"").SingleAsync(ct);
        if (status == "committed") return previous.Result;
        if (status != "aborted") throw new InvalidOperationException("The previous authentication transaction outcome is unavailable.");
      }

      var transactionId = await db.Database.SqlQuery<string>(
        $"SELECT pg_current_xact_id()::text AS \"Value\"").SingleAsync(ct);
      var result = await operation();
      previous = new CompletedOperation<TResult>(transactionId, result);
      return result;
    }, ct);
  }

  private sealed record CompletedOperation<TResult>(string TransactionId, TResult Result);
}
