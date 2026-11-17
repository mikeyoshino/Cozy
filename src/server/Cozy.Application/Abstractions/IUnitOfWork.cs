namespace Cozy.Application.Abstractions;

/// <summary>Transactional boundary exposed to handlers; implemented by the EF Core context.</summary>
public interface IUnitOfWork
{
  Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
