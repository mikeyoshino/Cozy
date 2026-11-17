namespace Cozy.Features.Gigs.GetVenueSchedule;

public sealed class GetVenueScheduleEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        GetVenueScheduleRequest.RouteTemplate,
        async (
          Guid venueId,
          DateOnly? from,
          DateOnly? to,
          ISender sender,
          CancellationToken cancellationToken) =>
          (await sender.Send(new GetVenueScheduleRequest(venueId, from, to), cancellationToken)).ToHttpResult())
      .WithName(GetVenueScheduleRequest.RouteName)
      .WithTags("Gigs")
      .AllowAnonymous();
}
