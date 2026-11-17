namespace Cozy.Contracts.Features.Ticketing.PurchaseTicket;

public sealed record PurchaseTicketCommand(Guid TicketTypeId, int Quantity)
  : IRequest<Result<PurchaseTicketResponse>>
{
  public const string RouteTemplate = "api/v1/ticketing/orders";
  public const string RouteName = "tickets-purchase";

  public string Path => RouteTemplate;
}

public sealed record PurchaseTicketResponse(Guid OrderId, decimal Total, IReadOnlyList<string> TicketCodes);

public sealed class PurchaseTicketValidator : AbstractValidator<PurchaseTicketCommand>
{
  public PurchaseTicketValidator()
  {
    RuleFor(request => request.TicketTypeId).NotEmpty();
    RuleFor(request => request.Quantity).InclusiveBetween(1, 10);
  }
}
