namespace Cozy.Features.Ticketing.CheckInTicket;

public static class CheckInTicket
{
  public static class Route
  {
    public const string Pattern = "api/v1/ticketing/check-in";
    public const string Name = "tickets.check-in";
  }

  public sealed record Command(string Code) : IRequest<Result<Response>>;

  public sealed record Response(Guid TicketId, Guid OwnerUserId, DateTimeOffset CheckedInAt);

  public sealed class Validator : AbstractValidator<Command>
  {
    public Validator() => RuleFor(command => command.Code).NotEmpty().MaximumLength(32);
  }
}
