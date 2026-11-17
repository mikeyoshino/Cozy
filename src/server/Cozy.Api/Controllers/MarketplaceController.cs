namespace Cozy.Api.Controllers;

using Cozy.Application.Marketplace.BuyListing;
using Cozy.Application.Marketplace.CreateListing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class MarketplaceController(ISender sender) : ApiControllerBase
{
  [HttpPost(CreateListingCommand.RouteTemplate)]
  [Authorize]
  public async Task<IActionResult> Create(
    [FromBody] CreateListingCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpPost(BuyListingCommand.RouteTemplate)]
  [Authorize]
  public async Task<IActionResult> Reserve(
    [FromRoute] Guid listingId,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(new BuyListingCommand(listingId), cancellationToken));
}
