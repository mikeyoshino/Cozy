namespace Cozy.Application.Abstractions;

using System.Linq.Expressions;

/// <summary>
/// One repository for every aggregate. Aggregates are only ever loaded and saved through this
/// surface, so a handler never sees EF Core specifics beyond the query it composes.
/// </summary>
public interface IRepository<TEntity> where TEntity : class
{
  /// <summary>Composable query for ordering, paging and projections.</summary>
  IQueryable<TEntity> Query();

  Task<TEntity?> FindAsync(
    Expression<Func<TEntity, bool>> predicate,
    CancellationToken cancellationToken = default);

  Task<List<TEntity>> ListAsync(
    Expression<Func<TEntity, bool>> predicate,
    CancellationToken cancellationToken = default);

  void Add(TEntity entity);

  void Remove(TEntity entity);
}
