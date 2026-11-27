namespace Cozy.Api.Features.Identity;

using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

[ApiController]
public sealed class IdentityController(ISender sender) : ApiControllerBase
{
  [HttpPost(VerifyOtpCommand.RouteTemplate)]
  [EndpointName(VerifyOtpCommand.RouteName)]
  [AllowAnonymous]
  [EnableRateLimiting(CustomerAuthLimit.Policy)]
  public async Task<IActionResult> VerifyOtp(
    [FromBody] VerifyOtpCommand command,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(command, cancellationToken));
  }

  [HttpPost(LoginEmailCommand.RouteTemplate)]
  [EndpointName(LoginEmailCommand.RouteName)]
  [AllowAnonymous]
  [EnableRateLimiting(CustomerAuthLimit.Policy)]
  public async Task<IActionResult> LoginEmail([FromBody] LoginEmailCommand command, CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpPost(RegisterEmailCommand.RouteTemplate)]
  [EndpointName(RegisterEmailCommand.RouteName)]
  [AllowAnonymous]
  [EnableRateLimiting(CustomerAuthLimit.Policy)]
  public async Task<IActionResult> RegisterEmail([FromBody] RegisterEmailCommand command, CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpPost(RequestOtpCommand.RouteTemplate)]
  [EndpointName(RequestOtpCommand.RouteName)]
  [AllowAnonymous]
  [EnableRateLimiting(CustomerAuthLimit.Policy)]
  public async Task<IActionResult> RequestOtp([FromBody] RequestOtpCommand command, CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpGet(GetMeQuery.RouteTemplate)]
  [EndpointName(GetMeQuery.RouteName)]
  [Authorize]
  public async Task<IActionResult> Me(CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(new GetMeQuery(), cancellationToken));
  }
}
