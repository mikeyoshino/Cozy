namespace Cozy.Contracts.Features.Radar.SearchRadar;

public sealed record SearchRadarQuery(
  double Latitude,
  double Longitude,
  double RadiusKm,
  IReadOnlyList<Guid>? GenreIds,
  int Take = 30) : IRequest<Result<SearchRadarResponse>>
{
  public const string RouteTemplate = "api/v1/radar";
  public const string RouteName = "radar.search";

  public string Path =>
    $"api/v1/radar?latitude={Latitude}&longitude={Longitude}&radiusKm={RadiusKm}&take={Take}";
}

public sealed record SearchRadarResponse(IReadOnlyList<RadarVenue> Venues);

public sealed record RadarVenue(
  Guid Id,
  string Name,
  string AddressLine,
  double Latitude,
  double Longitude,
  IReadOnlyList<Guid> GenreIds);

public sealed class SearchRadarValidator : AbstractValidator<SearchRadarQuery>
{
  public SearchRadarValidator()
  {
    RuleFor(request => request.Latitude).InclusiveBetween(-90, 90);
    RuleFor(request => request.Longitude).InclusiveBetween(-180, 180);
    RuleFor(request => request.RadiusKm).InclusiveBetween(0.5, 50);
    RuleFor(request => request.Take).InclusiveBetween(1, 100);
  }
}
