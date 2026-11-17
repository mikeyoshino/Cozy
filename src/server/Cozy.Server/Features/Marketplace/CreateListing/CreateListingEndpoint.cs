namespace Cozy.Features.Marketplace.CreateListing;

public sealed class CreateListingEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CreateListing.Route.Pattern,
        async (CreateListing.Command command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(CreateListing.Route.Name)
      .WithTags("Marketplace")
      .RequireAuthorization();
}
