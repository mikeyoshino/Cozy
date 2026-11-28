namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.DiscoverProfiles;
using Cozy.Contracts.Features.Profiles.UpdateOwnProfile;

public interface IProfilesApi
{
  Task<ApiResult<OwnProfileDto>> GetOwnProfileAsync(CancellationToken cancellationToken = default);
  Task<ApiResult<OwnProfileDto>> UpdateOwnProfileAsync(UpdateOwnProfileCommand command, CancellationToken cancellationToken = default);
  Task<ApiResult<DiscoveryPage>> DiscoverAsync(DiscoverProfilesQuery query, CancellationToken cancellationToken = default);
  Task<ApiResult<PublicProfileDto>> GetPublicProfileAsync(Guid userId, CancellationToken cancellationToken = default);
}
