namespace Cozy.Contracts.Features.Ticketing.CheckInTicket;

public sealed record CheckInTicketCommand(string Code) : IRequest<Result<CheckInTicketResponse>>
{
  public const string RouteTemplate = "api/v1/club/ticketing/check-in";
  public const string RouteName = "tickets-check-in";

  public string Path => RouteTemplate;
}

public sealed record CheckInTicketResponse(Guid TicketId, Guid OwnerUserId, DateTimeOffset CheckedInAt);

public sealed class CheckInTicketValidator : AbstractValidator<CheckInTicketCommand>
{
  public CheckInTicketValidator() => RuleFor(request => request.Code).NotEmpty().MaximumLength(32);
}
