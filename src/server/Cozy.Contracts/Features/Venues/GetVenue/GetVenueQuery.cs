namespace Cozy.Contracts.Features.Venues.GetVenue;

public sealed record GetVenueQuery(Guid VenueId) : IRequest<Result<GetVenueResponse>>
{
  public const string RouteTemplate = "api/v1/venues/{venueId:guid}";
  public const string RouteName = "venues-get";

  public string Path => $"api/v1/venues/{VenueId}";
}

public sealed record GetVenueResponse(
  Guid Id,
  string Name,
  string AddressLine,
  double Latitude,
  double Longitude,
  IReadOnlyList<Guid> GenreIds,
  string? VenueType = null,
  string TimeZoneId = "Asia/Bangkok",
  string? CoverImageUrl = null,
  string? DisplayHours = null);

public sealed class GetVenueValidator : AbstractValidator<GetVenueQuery>
{
  public GetVenueValidator() => RuleFor(request => request.VenueId).NotEmpty();
}
