namespace Cozy.Api.Features.Chat;

using Cozy.Contracts.Features.Chat.Safety;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController, Authorize]
public sealed class SocialSafetyController(ISender sender) : ApiControllerBase
{
  [HttpPost(BlockUserCommand.RouteTemplate)]
  [EndpointName(BlockUserCommand.RouteName)]
  public async Task<IActionResult> Block(BlockUserCommand command, CancellationToken ct) => ToActionResult(await sender.Send(command, ct));
  [HttpPost(ReportUserCommand.RouteTemplate)]
  [EndpointName(ReportUserCommand.RouteName)]
  public async Task<IActionResult> Report(ReportUserCommand command, CancellationToken ct) => ToActionResult(await sender.Send(command, ct));
}
