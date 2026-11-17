namespace Cozy.Features.Gigs.CreateGig;

public sealed class CreateGigEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CreateGigRequest.RouteTemplate,
        async (Guid venueId, CreateGigRequest command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command with { VenueId = venueId }, cancellationToken)).ToHttpResult())
      .WithName(CreateGigRequest.RouteName)
      .WithTags("Gigs")
      .RequireAuthorization();
}
