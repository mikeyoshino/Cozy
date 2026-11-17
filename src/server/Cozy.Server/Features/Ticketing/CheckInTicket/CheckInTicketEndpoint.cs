namespace Cozy.Features.Ticketing.CheckInTicket;

public sealed class CheckInTicketEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CheckInTicketRequest.RouteTemplate,
        async (CheckInTicketRequest command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(CheckInTicketRequest.RouteName)
      .WithTags("Ticketing")
      .RequireAuthorization("StoreOnly");
}
