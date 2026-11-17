namespace Cozy.Features.Radar.SearchRadar;

public static class SearchRadar
{
  public static class Route
  {
    public const string Pattern = "api/v1/radar";
    public const string Name = "radar.search";
  }

  public sealed record Query(
    double Latitude,
    double Longitude,
    double RadiusKm,
    IReadOnlyList<Guid>? GenreIds,
    int Take = 30) : IRequest<Result<Response>>;

  public sealed record Response(IReadOnlyList<VenuePinDto> Venues);

  public sealed record VenuePinDto(
    Guid Id,
    string Name,
    string AddressLine,
    double Latitude,
    double Longitude,
    IReadOnlyList<Guid> GenreIds);

  public sealed class Validator : AbstractValidator<Query>
  {
    public Validator()
    {
      RuleFor(query => query.Latitude).InclusiveBetween(-90, 90);
      RuleFor(query => query.Longitude).InclusiveBetween(-180, 180);
      RuleFor(query => query.RadiusKm).InclusiveBetween(0.5, 50);
      RuleFor(query => query.Take).InclusiveBetween(1, 100);
    }
  }
}
