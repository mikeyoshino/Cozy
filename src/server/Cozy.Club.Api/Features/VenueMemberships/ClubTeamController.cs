namespace Cozy.Club.Api.Features.VenueMemberships;

using Cozy.Api.Shared.Controllers;
using Cozy.Application.Abstractions;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/v1/club/venues")]
public sealed class ClubTeamController(IClubTeamService teams) : ApiControllerBase
{
  [HttpGet("mine")]
  [EndpointName("club-venues-mine")]
  public async Task<ApiResponse<ClubVenueSummary[]>> Mine(CancellationToken ct)
  {
    return ApiResponse<ClubVenueSummary[]>.Ok(await teams.ListVenuesAsync(ct));
  }

  [HttpGet("{venueId:guid}/permissions/me")]
  [EndpointName("club-permissions-me")]
  public async Task<IActionResult> Permissions(Guid venueId, CancellationToken ct)
  {
    return ToActionResult(await teams.PermissionsAsync(venueId, ct));
  }

  [HttpGet("{venueId:guid}/staff")]
  [EndpointName("club-team")]
  public async Task<IActionResult> Staff(Guid venueId, CancellationToken ct)
  {
    return ToActionResult(await teams.ReadAsync(venueId, ct));
  }

  [HttpPost("{venueId:guid}/roles")]
  [EndpointName("club-role-create")]
  public async Task<IActionResult> CreateRole(Guid venueId, CreateClubRole input, CancellationToken ct)
  {
    return ToActionResult(await teams.CreateRoleAsync(venueId, input, ct));
  }

  [HttpPatch("{venueId:guid}/roles/{roleId:guid}")]
  [EndpointName("club-role-edit")]
  public async Task<IActionResult> EditRole(Guid venueId, Guid roleId, EditClubRole input, CancellationToken ct)
  {
    return ToActionResult(await teams.UpdateRoleAsync(venueId, roleId, input, ct));
  }

  [HttpPut("{venueId:guid}/members/{userId:guid}")]
  [EndpointName("club-member-assign")]
  public async Task<IActionResult> SetMember(Guid venueId, Guid userId, SetClubMember input, CancellationToken ct)
  {
    return ToActionResult(await teams.SetMemberAsync(venueId, userId, input, ct));
  }

  [HttpGet("{venueId:guid}/audit")]
  [EndpointName("club-audit")]
  public async Task<IActionResult> Audit(Guid venueId, CancellationToken ct)
  {
    return ToActionResult(await teams.AuditAsync(venueId, ct));
  }
}
