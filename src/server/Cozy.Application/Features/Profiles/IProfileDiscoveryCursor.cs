namespace Cozy.Application.Features.Profiles;

public interface IProfileDiscoveryCursor
{
  string Protect(Guid actor, long preferenceVersion, DiscoveryKey key);
  DiscoveryKey? Unprotect(string cursor, Guid actor, long preferenceVersion);
}
