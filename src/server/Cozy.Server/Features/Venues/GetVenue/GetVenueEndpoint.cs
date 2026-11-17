namespace Cozy.Features.Venues.GetVenue;

public sealed class GetVenueEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        GetVenue.Route.Pattern,
        async (Guid venueId, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(new GetVenue.Query(venueId), cancellationToken)).ToHttpResult())
      .WithName(GetVenue.Route.Name)
      .WithTags("Venues")
      .AllowAnonymous();
}
