namespace Cozy.Api.Features.Feed;

using Cozy.Contracts.Features.Feed.CreatePost;
using Cozy.Contracts.Features.Feed.GetFeed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class FeedController(ISender sender) : ApiControllerBase
{
  [HttpGet(GetFeedQuery.RouteTemplate)]
  [EndpointName(GetFeedQuery.RouteName)]
  [AllowAnonymous]
  public async Task<IActionResult> Get(
    [FromQuery] int? page,
    [FromQuery] int? pageSize,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(new GetFeedQuery(page ?? 1, pageSize ?? 20), cancellationToken));
  }

  [HttpPost(CreatePostCommand.RouteTemplate)]
  [EndpointName(CreatePostCommand.RouteName)]
  [Authorize]
  public async Task<IActionResult> Create(
    [FromBody] CreatePostCommand command,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(command, cancellationToken));
  }
}
