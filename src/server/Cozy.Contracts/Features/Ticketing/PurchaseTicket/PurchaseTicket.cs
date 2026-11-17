namespace Cozy.Features.Ticketing.PurchaseTicket;

public static class PurchaseTicket
{
  public static class Route
  {
    public const string Pattern = "api/v1/ticketing/orders";
    public const string Name = "tickets.purchase";
  }

  public sealed record Command(Guid TicketTypeId, int Quantity) : IRequest<Result<Response>>;

  public sealed record Response(Guid OrderId, decimal Total, IReadOnlyList<string> TicketCodes);

  public sealed class Validator : AbstractValidator<Command>
  {
    public Validator()
    {
      RuleFor(command => command.TicketTypeId).NotEmpty();
      RuleFor(command => command.Quantity).InclusiveBetween(1, 10);
    }
  }
}
