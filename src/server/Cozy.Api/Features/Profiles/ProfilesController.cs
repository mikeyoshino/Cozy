namespace Cozy.Api.Features.Profiles;

using Cozy.Contracts.Features.Profiles.GetOwnProfile;
using Cozy.Contracts.Features.Profiles.DiscoverProfiles;
using Cozy.Contracts.Features.Profiles.GetPublicProfile;
using Cozy.Contracts.Features.Profiles.UpdateOwnProfile;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Authorize]
public sealed class ProfilesController(ISender sender) : ApiControllerBase
{
  [HttpGet(GetOwnProfileQuery.RouteTemplate)]
  [EndpointName(GetOwnProfileQuery.RouteName)]
  public async Task<IActionResult> GetOwnProfile(CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(new GetOwnProfileQuery(), cancellationToken));

  [HttpPut(UpdateOwnProfileCommand.RouteTemplate)]
  [EndpointName(UpdateOwnProfileCommand.RouteName)]
  public async Task<IActionResult> UpdateOwnProfile(
    [FromBody] UpdateOwnProfileCommand command, CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpGet(DiscoverProfilesQuery.RouteTemplate)]
  [EndpointName(DiscoverProfilesQuery.RouteName)]
  public async Task<IActionResult> DiscoverProfiles(
    [FromQuery] DiscoverProfilesQuery query, CancellationToken cancellationToken)
  {
    // MVC normalizes an explicitly empty string to null; it is not an absent cursor.
    if (query.Cursor is null && Request.Query.ContainsKey("cursor"))
      query = query with { Cursor = "" };
    return ToActionResult(await sender.Send(query, cancellationToken));
  }

  [HttpGet(GetPublicProfileQuery.RouteTemplate)]
  [EndpointName(GetPublicProfileQuery.RouteName)]
  public async Task<IActionResult> GetPublicProfile(
    [FromRoute] Guid userId, CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(new GetPublicProfileQuery(userId), cancellationToken));
}
