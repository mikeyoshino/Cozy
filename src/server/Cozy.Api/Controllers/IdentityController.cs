namespace Cozy.Api.Controllers;

using Cozy.Application.Identity.GetMe;
using Cozy.Application.Identity.VerifyOtp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class IdentityController(ISender sender) : ApiControllerBase
{
  [HttpPost(VerifyOtpCommand.RouteTemplate)]
  [AllowAnonymous]
  public async Task<IActionResult> VerifyOtp(
    [FromBody] VerifyOtpCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpGet(GetMeQuery.RouteTemplate)]
  [Authorize]
  public async Task<IActionResult> Me(CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(new GetMeQuery(), cancellationToken));
}
