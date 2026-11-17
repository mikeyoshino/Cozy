namespace Cozy.Contracts.Features.Radar.SearchRadar;

using System.Globalization;

public sealed record SearchRadarQuery(
  double Latitude,
  double Longitude,
  double RadiusKm,
  IReadOnlyList<Guid>? GenreIds,
  int Take = 30) : IRequest<Result<SearchRadarResponse>>
{
  public const string RouteTemplate = "api/v1/radar";
  public const string RouteName = "radar-search";

  /// <summary>Invariant culture so the coordinates never become "13,7563" on a comma locale.</summary>
  public string Path => string.Create(
    CultureInfo.InvariantCulture,
    $"api/v1/radar?latitude={Latitude}&longitude={Longitude}&radiusKm={RadiusKm}&take={Take}");
}

public sealed record SearchRadarResponse(IReadOnlyList<RadarEvent> Events);

public sealed record RadarEvent(
  Guid Id,
  Guid ArtistId,
  string ArtistName,
  string? ArtistImageUrl,
  Guid VenueId,
  string VenueName,
  string? VenueArea,
  DateTime StartsAt,
  decimal? PriceFrom,
  string Currency,
  double DistanceKm,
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
