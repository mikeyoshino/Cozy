namespace Cozy.Features.Venues.CreateVenue;

public sealed class CreateVenueEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CreateVenue.Route.Pattern,
        async (CreateVenue.Command command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(CreateVenue.Route.Name)
      .WithTags("Venues")
      .RequireAuthorization();
}
