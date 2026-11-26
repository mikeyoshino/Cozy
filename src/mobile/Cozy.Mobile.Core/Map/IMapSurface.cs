namespace Cozy.Mobile.Core.Map;

/// <summary>One nearby venue rendered at its location on the map.</summary>
public sealed record MapPin(
  Guid VenueId,
  double Latitude,
  double Longitude,
  string? ImageUrl,
  string Title,
  string Subtitle,
  bool HasFlashDeal = false,
  bool HasArtist = false,
  bool IsPerforming = false);

/// <summary>
/// The map operations the radar view model needs, free of any map vendor type so the view model is
/// unit-testable and the app can swap providers.
/// </summary>
public interface IMapSurface
{
  /// <summary>Raised when the user taps a pin, with its venue id.</summary>
  event EventHandler<Guid>? PinSelected;

  void SetCenter(double latitude, double longitude);

  void SetRadius(double radiusKm);

  void SetPins(IReadOnlyList<MapPin> pins);

  void SelectPin(Guid? venueId);
}
