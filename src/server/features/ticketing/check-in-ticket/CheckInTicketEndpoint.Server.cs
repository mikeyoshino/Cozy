namespace Cozy.Features.Ticketing.CheckInTicket;

public sealed class CheckInTicketEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(
        CheckInTicket.Route.Pattern,
        async (CheckInTicket.Command command, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(command, cancellationToken)).ToHttpResult())
      .WithName(CheckInTicket.Route.Name)
      .WithTags("Ticketing")
      .RequireAuthorization("StoreOnly");
}
