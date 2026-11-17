namespace Cozy.Mobile.Core.Map;

/// <summary>One radar event rendered as a map pin (venue coordinates, not the user's).</summary>
public sealed record MapPin(
  Guid EventId,
  double Latitude,
  double Longitude,
  string? ImageUrl,
  string Title,
  string Subtitle);

/// <summary>
/// The map operations the radar view model needs, free of any map vendor type so the view model is
/// unit-testable and the app can swap providers.
/// </summary>
public interface IMapSurface
{
  /// <summary>Raised when the user taps a pin, with that pin's event id.</summary>
  event EventHandler<Guid>? PinSelected;

  void SetCenter(double latitude, double longitude);

  void SetRadius(double radiusKm);

  void SetPins(IReadOnlyList<MapPin> pins);

  void SelectPin(Guid? eventId);
}
