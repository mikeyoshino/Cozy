namespace Cozy.Features.Venues.GetVenue;

public sealed class GetVenueEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        GetVenueRequest.RouteTemplate,
        async (Guid venueId, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(new GetVenueRequest(venueId), cancellationToken)).ToHttpResult())
      .WithName(GetVenueRequest.RouteName)
      .WithTags("Venues")
      .AllowAnonymous();
}
