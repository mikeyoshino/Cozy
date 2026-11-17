namespace Cozy.Api.Controllers;

using Cozy.Application.Feed.CreatePost;
using Cozy.Application.Feed.GetFeed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class FeedController(ISender sender) : ApiControllerBase
{
  [HttpGet(GetFeedQuery.RouteTemplate)]
  [AllowAnonymous]
  public async Task<IActionResult> Get(
    [FromQuery] int? page,
    [FromQuery] int? pageSize,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(new GetFeedQuery(page ?? 1, pageSize ?? 20), cancellationToken));

  [HttpPost(CreatePostCommand.RouteTemplate)]
  [Authorize]
  public async Task<IActionResult> Create(
    [FromBody] CreatePostCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));
}
