namespace Cozy.Application.Abstractions;

/// <summary>Commits everything the handler staged in one transaction.</summary>
public interface IUnitOfWork
{
  IRepository<TEntity> Repository<TEntity>() where TEntity : class;

  /// <summary>Runs a retriable transaction. Stage and save changes inside the callback.
  /// A failed operation, or a result rejected by shouldCommit, rolls back the transaction.</summary>
  Task<TResult> ExecuteInTransactionAsync<TResult>(
    Func<Task<TResult>> operation,
    CancellationToken cancellationToken,
    Func<TResult, bool>? shouldCommit = null);

  Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
