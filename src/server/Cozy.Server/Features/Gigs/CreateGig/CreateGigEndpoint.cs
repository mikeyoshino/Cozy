namespace Cozy.Features.Gigs.CreateGig;

public sealed class CreateGigEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CreateGig.Route.Pattern,
        async (Guid venueId, CreateGig.Command command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command with { VenueId = venueId }, cancellationToken)).ToHttpResult())
      .WithName(CreateGig.Route.Name)
      .WithTags("Gigs")
      .RequireAuthorization();
}
