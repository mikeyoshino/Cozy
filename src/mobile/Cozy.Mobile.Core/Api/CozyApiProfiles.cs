namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.DiscoverProfiles;
using Cozy.Contracts.Features.Profiles.GetOwnProfile;
using Cozy.Contracts.Features.Profiles.GetPublicProfile;
using Cozy.Contracts.Features.Profiles.UpdateOwnProfile;

public sealed partial class CozyApi : IProfilesApi
{
  public Task<ApiResult<OwnProfileDto>> GetOwnProfileAsync(CancellationToken cancellationToken = default) =>
    GetAsync<OwnProfileDto>(new GetOwnProfileQuery().Path, cancellationToken);

  public Task<ApiResult<OwnProfileDto>> UpdateOwnProfileAsync(UpdateOwnProfileCommand command, CancellationToken cancellationToken = default) =>
    SendAsync<OwnProfileDto>(HttpMethod.Put, command.Path, command, cancellationToken);

  public Task<ApiResult<DiscoveryPage>> DiscoverAsync(DiscoverProfilesQuery query, CancellationToken cancellationToken = default) =>
    GetAsync<DiscoveryPage>(query.Path, cancellationToken);

  public Task<ApiResult<PublicProfileDto>> GetPublicProfileAsync(Guid userId, CancellationToken cancellationToken = default) =>
    GetAsync<PublicProfileDto>(new GetPublicProfileQuery(userId).Path, cancellationToken);
}
