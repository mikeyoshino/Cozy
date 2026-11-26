namespace Cozy.Contracts.Features.Venues.CreateVenue;

public sealed record CreateVenueCommand(
  string Name,
  string AddressLine,
  double Latitude,
  double Longitude,
  IReadOnlyList<Guid> GenreIds,
  string TimeZoneId = "Asia/Bangkok") : IRequest<Result<CreateVenueResponse>>
{
  public const string RouteTemplate = "api/v1/club/venues";
  public const string RouteName = "venues-create";

  /// <summary>Concrete path the club client posts to.</summary>
  public string Path => RouteTemplate;
}

public sealed record CreateVenueResponse(Guid VenueId);

public sealed class CreateVenueValidator : AbstractValidator<CreateVenueCommand>
{
  public CreateVenueValidator()
  {
    RuleFor(request => request.Name).NotEmpty().MaximumLength(160);
    RuleFor(request => request.AddressLine).NotEmpty().MaximumLength(400);
    RuleFor(request => request.Latitude).InclusiveBetween(-90, 90);
    RuleFor(request => request.Longitude).InclusiveBetween(-180, 180);
    RuleFor(request => request.GenreIds).NotEmpty();
    RuleFor(request => request.TimeZoneId).NotEmpty().MaximumLength(128)
      .Must(zone => zone is not null && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
      .WithMessage("Select a valid time zone.");
  }
}
