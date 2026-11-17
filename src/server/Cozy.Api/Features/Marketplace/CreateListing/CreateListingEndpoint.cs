namespace Cozy.Features.Marketplace.CreateListing;

public sealed class CreateListingEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CreateListingRequest.RouteTemplate,
        async (CreateListingRequest command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(CreateListingRequest.RouteName)
      .WithTags("Marketplace")
      .RequireAuthorization();
}
