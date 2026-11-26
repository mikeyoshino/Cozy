namespace Cozy.Contracts.Features.Radar.SearchRadar;

using System.Globalization;
using Cozy.Contracts.Features.Promotions;

public sealed record SearchRadarQuery(
  double Latitude,
  double Longitude,
  double RadiusKm,
  IReadOnlyList<Guid>? GenreIds,
  int Take = 30) : IRequest<Result<SearchRadarResponse>>
{
  public const string RouteTemplate = "api/v1/radar";
  public const string RouteName = "radar-search";

  /// <summary>
  /// Invariant culture so the coordinates never become "13,7563" on a comma locale. The selected
  /// genres are repeated <c>genreIds</c> keys (GUIDs, culture-free) so the API can filter on any of them.
  /// </summary>
  public string Path
  {
    get
    {
      var path = string.Create(
        CultureInfo.InvariantCulture,
        $"api/v1/radar?latitude={Latitude}&longitude={Longitude}&radiusKm={RadiusKm}&take={Take}");

      if (GenreIds is not { Count: > 0 })
      {
        return path;
      }

      var genres = string.Join("&", GenreIds.Select(genreId => $"genreIds={genreId}"));

      return $"{path}&{genres}";
    }
  }
}

public sealed record SearchRadarResponse(IReadOnlyList<RadarEvent> Events, IReadOnlyList<RadarOfferVenue>? Venues = null,
  IReadOnlyList<RadarVenue>? NearbyVenues = null, DateTimeOffset? NextArtistChangeAtUtc = null);

public sealed record RadarVenue(Guid VenueId, string VenueName, double Latitude, double Longitude,
  double DistanceKm, string AddressLine, string? VenueArea = null, RadarFeaturedArtist? FeaturedArtist = null,
  string TimeZoneId = "Asia/Bangkok");

public sealed record RadarFeaturedArtist(Guid ArtistId, string ArtistName, string? ArtistImageUrl,
  DateTimeOffset StartsAtUtc, DateTimeOffset EndsAtUtc);

public sealed record RadarOfferVenue(Guid VenueId, string VenueName, double Latitude, double Longitude,
  double DistanceKm, IReadOnlyList<PublicOffer> Offers);

public sealed record RadarEvent(
  Guid Id,
  Guid ArtistId,
  string ArtistName,
  string? ArtistImageUrl,
  Guid VenueId,
  string VenueName,
  string? VenueArea,
  double Latitude,
  double Longitude,
  DateTime StartsAt,
  decimal? PriceFrom,
  string Currency,
  double DistanceKm,
  IReadOnlyList<Guid> GenreIds,
  string? Title = null, string? StageName = null, string? CustomerMessage = null);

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
