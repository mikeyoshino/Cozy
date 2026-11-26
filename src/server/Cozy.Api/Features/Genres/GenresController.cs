namespace Cozy.Api.Features.Genres;

using Cozy.Contracts.Features.Genres.GetGenres;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class GenresController(ISender sender) : ApiControllerBase
{
  [HttpGet(GetGenresQuery.RouteTemplate)]
  [EndpointName(GetGenresQuery.RouteName)]
  [AllowAnonymous]
  public async Task<IActionResult> Get(CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(new GetGenresQuery(), cancellationToken));
  }
}
