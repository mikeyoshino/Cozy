namespace Cozy.Features.Venues.CreateVenue;

public sealed class CreateVenueEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CreateVenueRequest.RouteTemplate,
        async (CreateVenueRequest command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(CreateVenueRequest.RouteName)
      .WithTags("Venues")
      .RequireAuthorization();
}
