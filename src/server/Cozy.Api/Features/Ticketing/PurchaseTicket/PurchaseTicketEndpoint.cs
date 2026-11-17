namespace Cozy.Features.Ticketing.PurchaseTicket;

public sealed class PurchaseTicketEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        PurchaseTicketRequest.RouteTemplate,
        async (PurchaseTicketRequest command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(PurchaseTicketRequest.RouteName)
      .WithTags("Ticketing")
      .RequireAuthorization();
}
