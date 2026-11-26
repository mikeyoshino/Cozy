namespace Cozy.Api.Features.Marketplace;

using Cozy.Contracts.Features.Marketplace.BuyListing;
using Cozy.Contracts.Features.Marketplace.CreateListing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
public sealed class MarketplaceController(ISender sender) : ApiControllerBase
{
  [HttpPost(CreateListingCommand.RouteTemplate)]
  [EndpointName(CreateListingCommand.RouteName)]
  [Authorize]
  public async Task<IActionResult> Create(
    [FromBody] CreateListingCommand command,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(command, cancellationToken));
  }

  [HttpPost(BuyListingCommand.RouteTemplate)]
  [EndpointName(BuyListingCommand.RouteName)]
  [Authorize]
  public async Task<IActionResult> Reserve(
    [FromRoute] Guid listingId,
    CancellationToken cancellationToken)
  {
    return ToActionResult(await sender.Send(new BuyListingCommand(listingId), cancellationToken));
  }
}
