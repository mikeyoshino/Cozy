namespace Cozy.Application.Abstractions;

public interface ISocialRecovery
{
  Task<bool> IsAdministratorAsync(UserId actor, CancellationToken ct);
  Task ReplayAsync(UserId actor, string reason, CancellationToken ct);
}
