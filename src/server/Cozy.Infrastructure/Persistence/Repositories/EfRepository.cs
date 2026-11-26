namespace Cozy.Infrastructure.Persistence.Repositories;

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

/// <summary>The single generic repository used by every handler.</summary>
public sealed class EfRepository<TEntity>(CozyDbContext dbContext) : IRepository<TEntity>
  where TEntity : class
{
  public IQueryable<TEntity> Query() => dbContext.Set<TEntity>();

  public ValueTask<TEntity?> FindByKeyAsync(object?[] key, CancellationToken cancellationToken = default) =>
    dbContext.Set<TEntity>().FindAsync(key, cancellationToken);

  public Task<TEntity?> FindAsync(
    Expression<Func<TEntity, bool>> predicate,
    CancellationToken cancellationToken = default) =>
    dbContext.Set<TEntity>().FirstOrDefaultAsync(predicate, cancellationToken);

  public Task<List<TEntity>> ListAsync(
    Expression<Func<TEntity, bool>> predicate,
    CancellationToken cancellationToken = default) =>
    dbContext.Set<TEntity>().Where(predicate).ToListAsync(cancellationToken);

  public void Add(TEntity entity) => dbContext.Set<TEntity>().Add(entity);

  public void AddRange(params TEntity[] entities) => dbContext.Set<TEntity>().AddRange(entities);

  public void Remove(TEntity entity) => dbContext.Set<TEntity>().Remove(entity);
}
