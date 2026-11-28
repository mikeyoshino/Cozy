namespace Cozy.Api.Features.Chat;

using Cozy.Contracts.Features.Chat.ReplaySocialWork;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController, Authorize]
public sealed class SocialRecoveryController(ISender sender) : ApiControllerBase
{
  [HttpPost(ReplaySocialWorkCommand.RouteTemplate)]
  [EndpointName(ReplaySocialWorkCommand.RouteName)]
  public async Task<IActionResult> Replay([FromBody] ReplaySocialWorkCommand command, CancellationToken ct) =>
    ToActionResult(await sender.Send(command, ct));
}
