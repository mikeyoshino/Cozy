namespace Cozy.Contracts.Features.Parties.CreateParty;

[method: System.Text.Json.Serialization.JsonConstructor]
public sealed record CreatePartyCommand(string Name, Guid? VenueId, string? Location,
  DateOnly Date, TimeOnly Time, DateOnly? EndDate, TimeOnly? EndTime,
  long Capacity, int MinimumAge = 20, int? MaximumAge = null, string TimeZoneId = "Asia/Bangkok",
  Guid? ClientCreationId = null)
  : IRequest<Result<PartyDto>>
{
  public CreatePartyCommand(string name, Guid? venueId, string? location,
    DateOnly date, TimeOnly time, DateOnly? endDate, TimeOnly? endTime,
    long capacity, int minimumAge, int? maximumAge, string timeZoneId)
    : this(name, venueId, location, date, time, endDate, endTime, capacity, minimumAge, maximumAge, timeZoneId, null) { }

  public const string RouteTemplate = "api/v1/parties";
  public const string RouteName = "parties.create";
}

public sealed class CreatePartyValidator : AbstractValidator<CreatePartyCommand>
{
  public CreatePartyValidator()
  {
    RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
    RuleFor(x => x.ClientCreationId).Must(x => x is null || x != Guid.Empty);
    RuleFor(x => x.Capacity).GreaterThanOrEqualTo(2);
    RuleFor(x => x.MinimumAge).GreaterThanOrEqualTo(20);
    RuleFor(x => x.MaximumAge).Must((x, max) => max is null || max >= x.MinimumAge);
    RuleFor(x => x.VenueId).Must(x => x is null || x != Guid.Empty);
    RuleFor(x => x.Location).MaximumLength(300);
    RuleFor(x => x).Must(x => x.VenueId is not null || !string.IsNullOrWhiteSpace(x.Location));
    RuleFor(x => x).Must(x => x.EndDate is null == (x.EndTime is null));
    RuleFor(x => x.TimeZoneId).NotEmpty().MaximumLength(100);
  }
}
