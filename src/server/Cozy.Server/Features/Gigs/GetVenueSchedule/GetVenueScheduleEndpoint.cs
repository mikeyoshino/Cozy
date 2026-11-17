namespace Cozy.Features.Gigs.GetVenueSchedule;

public sealed class GetVenueScheduleEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        GetVenueSchedule.Route.Pattern,
        async (
          Guid venueId,
          DateOnly? from,
          DateOnly? to,
          ISender sender,
          CancellationToken cancellationToken) =>
          (await sender.Send(new GetVenueSchedule.Query(venueId, from, to), cancellationToken)).ToHttpResult())
      .WithName(GetVenueSchedule.Route.Name)
      .WithTags("Gigs")
      .AllowAnonymous();
}
