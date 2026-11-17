namespace Cozy.Features.Marketplace.BuyListing;

public sealed class BuyListingEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        BuyListingRequest.RouteTemplate,
        async (Guid listingId, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(new BuyListingRequest(listingId), cancellationToken)).ToHttpResult())
      .WithName(BuyListingRequest.RouteName)
      .WithTags("Marketplace")
      .RequireAuthorization();
}
