namespace Cozy.Api.Features.Identity;

using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class IdentityController(ISender sender) : ApiControllerBase
{
  [HttpPost(VerifyOtpCommand.RouteTemplate)]
  [EndpointName(VerifyOtpCommand.RouteName)]
  [AllowAnonymous]
  public async Task<IActionResult> VerifyOtp(
    [FromBody] VerifyOtpCommand command,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(command, cancellationToken));
  }

  [HttpGet(GetMeQuery.RouteTemplate)]
  [EndpointName(GetMeQuery.RouteName)]
  [Authorize]
  public async Task<IActionResult> Me(CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(new GetMeQuery(), cancellationToken));
  }
}
