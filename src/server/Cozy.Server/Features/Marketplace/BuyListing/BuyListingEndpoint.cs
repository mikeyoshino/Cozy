namespace Cozy.Features.Marketplace.BuyListing;

public sealed class BuyListingEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        BuyListing.Route.Pattern,
        async (Guid listingId, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(new BuyListing.Command(listingId), cancellationToken)).ToHttpResult())
      .WithName(BuyListing.Route.Name)
      .WithTags("Marketplace")
      .RequireAuthorization();
}
