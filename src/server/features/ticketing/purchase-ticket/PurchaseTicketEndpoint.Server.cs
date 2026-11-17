namespace Cozy.Features.Ticketing.PurchaseTicket;

public sealed class PurchaseTicketEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        PurchaseTicket.Route.Pattern,
        async (PurchaseTicket.Command command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(PurchaseTicket.Route.Name)
      .WithTags("Ticketing")
      .RequireAuthorization();
}
