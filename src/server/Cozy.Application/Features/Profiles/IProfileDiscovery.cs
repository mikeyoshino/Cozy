namespace Cozy.Application.Features.Profiles;

using Cozy.Contracts.Features.Profiles;

public sealed record DiscoveryKey(int SharedCount, Guid UserId);

public interface IProfileDiscovery
{
  Task<DiscoveryPage> DiscoverAsync(Guid actor, DiscoveryKey? after, int limit, CancellationToken cancellationToken);
  Task<PublicProfileDto?> PublicAsync(Guid actor, Guid target, CancellationToken cancellationToken);
}
