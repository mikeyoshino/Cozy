namespace Cozy.Features.Venues.GetVenue;

public sealed record GetVenueRequest(Guid VenueId) : IRequest<Result<GetVenueResponse>>
{
  public const string RouteTemplate = "api/v1/venues/{venueId:guid}";
  public const string RouteName = "venues.get";

  public string Path => $"api/v1/venues/{VenueId}";
}

public sealed record GetVenueResponse(
  Guid Id,
  string Name,
  string AddressLine,
  double Latitude,
  double Longitude,
  IReadOnlyList<Guid> GenreIds);

public sealed class GetVenueValidator : AbstractValidator<GetVenueRequest>
{
  public GetVenueValidator() => RuleFor(request => request.VenueId).NotEmpty();
}
