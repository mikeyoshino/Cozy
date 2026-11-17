namespace Cozy.Features.Venues.GetVenue;

public static class GetVenue
{
  public static class Route
  {
    public const string Pattern = "api/v1/venues/{venueId:guid}";
    public const string Name = "venues.get";
  }

  public sealed record Query(Guid VenueId) : IRequest<Result<Response>>;

  public sealed record Response(
    Guid Id,
    string Name,
    string AddressLine,
    double Latitude,
    double Longitude,
    IReadOnlyList<Guid> GenreIds);

  public sealed class Validator : AbstractValidator<Query>
  {
    public Validator() => RuleFor(query => query.VenueId).NotEmpty();
  }
}
