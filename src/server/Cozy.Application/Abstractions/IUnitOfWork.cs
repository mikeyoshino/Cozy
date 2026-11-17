namespace Cozy.Application.Abstractions;

/// <summary>Commits everything the handler staged in one transaction.</summary>
public interface IUnitOfWork
{
  Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
