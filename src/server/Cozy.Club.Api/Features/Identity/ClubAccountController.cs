namespace Cozy.Club.Api.Features.Identity;

using System.Security.Claims;
using Cozy.Application.Abstractions;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class ClubAccountController(ICurrentUser currentUser) : ControllerBase
{
  [HttpGet(ClubAccount.Route)]
  [EndpointName("club-me")]
  public ApiResponse<ClubAccount> Me()
  {
    return ApiResponse<ClubAccount>.Ok(
      new ClubAccount(currentUser.UserId, User.FindFirstValue("name") ?? User.Identity?.Name, currentUser.Role,
        User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email")));
  }
}
