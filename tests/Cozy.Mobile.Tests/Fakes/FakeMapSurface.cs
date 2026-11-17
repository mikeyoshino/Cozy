namespace Cozy.Mobile.Tests.Fakes;

using Cozy.Mobile.Core.Map;

/// <summary>Records the map calls the view model makes, and can fake the user tapping a pin.</summary>
public sealed class FakeMapSurface : IMapSurface
{
  public event EventHandler<Guid>? PinSelected;

  public (double Latitude, double Longitude)? Center { get; private set; }

  public double? RadiusKm { get; private set; }

  public IReadOnlyList<MapPin> Pins { get; private set; } = [];

  public Guid? SelectedPin { get; private set; }

  public void SetCenter(double latitude, double longitude) => Center = (latitude, longitude);

  public void SetRadius(double radiusKm) => RadiusKm = radiusKm;

  public void SetPins(IReadOnlyList<MapPin> pins) => Pins = pins;

  public void SelectPin(Guid? eventId) => SelectedPin = eventId;

  public void RaisePinSelected(Guid eventId) => PinSelected?.Invoke(this, eventId);
}
