#if !ANDROID
namespace Cozy.User.App.Features.Radar;

using System.Collections.ObjectModel;
using Cozy.Mobile.Core.Map;
using MPowerKit.GoogleMaps;

public partial class RadarPage
{
  private readonly ObservableCollection<Pin> portablePins = [];
  private readonly Dictionary<Guid, Pin> portableById = [];
  private readonly Dictionary<Pin, RadarPinGroup> portableGroups = [];
  private bool portableInitialized;
  private Circle? portableBoundary;
  private Pin? portableUser;
  private Circle? portableSelection;
  private IDispatcherTimer? portablePulse;
  private double portablePulsePhase;
  private HashSet<Guid> portableExpanded = [];
  private double? portableExpandedZoom;

  private void UpdatePortablePins()
  {
    if (!_nativeMapReady) { return; }
    if (!portableInitialized)
    {
      portableInitialized = true;
      MapView.Pins = portablePins;
      MapView.PinClick += pin =>
      {
        if (!portableGroups.TryGetValue(pin, out var group)) { return; }
        if (group.Pins.Count == 1) { PinSelected?.Invoke(this, group.Representative.VenueId); return; }
        portableExpanded = group.Pins.Select(item => item.VenueId).ToHashSet();
        portableExpandedZoom = MapView.CameraPosition.Zoom;
        var latitude = group.Pins.Average(p => p.Latitude);
        var longitude = group.Pins.Average(p => p.Longitude);
        var span = Math.Max(group.Pins.Max(p => Math.Abs(p.Latitude - latitude)), group.Pins.Max(p => Math.Abs(p.Longitude - longitude)));
        var zoom = Math.Max(MapView.CameraPosition.Zoom + 1, Math.Min(20, Math.Log2(360 / Math.Max(0.001, span * 5))));
        _ = MapView.AnimateCamera(CameraUpdateFactory.NewLatLngZoom(new Point(latitude, longitude), (float)zoom), 450);
      };
      portableBoundary = new Circle { Stroke = Color.FromArgb("#44ff4840"), StrokeThickness = 1, Fill = Colors.Transparent };
      portableSelection = new Circle { Stroke = Colors.Red, StrokeThickness = 2, Fill = Colors.Transparent, IsVisible = false };
      MapView.Circles = [portableBoundary, portableSelection];
      portableUser = new Pin { ShowInfoWindowOnPinSelection = false, AnchorX = 0.5, AnchorY = 0.5,
        Icon = new FontImageSource { FontFamily = "MaterialIcons", Glyph = "\ue061", Color = Colors.Red, Size = 16 } };
      portablePins.Add(portableUser);
    }
    var center = new Point(_viewModel.Center.Latitude, _viewModel.Center.Longitude);
    portableBoundary!.Center = center;
    portableBoundary.Radius = _viewModel.RadiusKm * 1000;
    portableBoundary.IsVisible = !_focused.HasValue;
    portableUser!.Position = center;
    portableUser.IsVisible = !_focused.HasValue;
    var meters = 156543.03392 * Math.Cos(center.X * Math.PI / 180) / Math.Pow(2, MapView.CameraPosition.Zoom);
    var cluster = meters * Math.Max(1, Width - 24) / 2000 > 5;
    if (portableExpandedZoom is { } previousZoom && MapView.CameraPosition.Zoom < previousZoom - 0.4)
    {
      portableExpanded.Clear();
      portableExpandedZoom = null;
    }
    else if (portableExpandedZoom.HasValue)
    {
      portableExpandedZoom = Math.Max(portableExpandedZoom.Value, MapView.CameraPosition.Zoom);
    }
    var projected = RadarProjection.Place(_pins, _viewModel.Center, _viewModel.RadiusKm, 1, 0)
      .SelectMany(group => group.Pins).Where(pin => _focused is null || _focused == pin.VenueId)
      .Select(pin => (Pin: pin, Position: MapView.ProjectMapCoordsToScreenLocation(new(pin.Latitude, pin.Longitude))))
      .Where(item => item.Position.HasValue).Select(item => (item.Pin, item.Position!.Value.X, item.Position.Value.Y)).ToArray();
    var groups = RadarProjection.GroupProjected(projected.Where(item => !portableExpanded.Contains(item.Pin.VenueId)), cluster ? 63 : 0)
      .Concat(projected.Where(item => portableExpanded.Contains(item.Pin.VenueId)).Select(item => new RadarPinGroup(item.X, item.Y, [item.Pin]))).ToArray();
    portableGroups.Clear();
    var keep = groups.Select(group => group.Representative.VenueId).ToHashSet();
    foreach (var id in portableById.Keys.Where(id => !keep.Contains(id)).ToArray())
    {
      portablePins.Remove(portableById[id]); portableById.Remove(id);
    }
    var occupied = new List<(double X, double Y, int Diameter)>();
    foreach (var group in groups)
    {
      var source = group.Representative;
      if (!portableById.TryGetValue(source.VenueId, out var pin))
      {
        pin = new Pin { AnchorX = 0.5, AnchorY = 0.5, ShowInfoWindowOnPinSelection = false };
        portableById[source.VenueId] = pin;
        portablePins.Add(pin);
      }
      var diameter = source.HasArtist ? 70 : 60;
      var origin = MapView.ProjectMapCoordsToScreenLocation(new(source.Latitude, source.Longitude)) ?? new Point(group.X, group.Y);
      var x = origin.X; var y = origin.Y;
      for (var attempt = 0; attempt < 400 && occupied.Any(other =>
        Math.Pow(x - other.X, 2) + Math.Pow(y - other.Y, 2) < Math.Pow((diameter + other.Diameter) / 2d + 6, 2)); attempt++)
      {
        var angle = attempt * 2.399963229728653;
        var distance = 12 * Math.Sqrt(attempt + 1);
        x = origin.X + Math.Cos(angle) * distance;
        y = origin.Y + Math.Sin(angle) * distance;
      }
      occupied.Add((x, y, diameter));
      pin.Position = MapView.ProjectScreenLocationToMapCoords(new(x, y)) ?? new(source.Latitude, source.Longitude);
      portableGroups[pin] = group;
      var key = $"{source.ImageUrl}:{group.Pins.Count}:{_focused == source.VenueId}";
      if (pin.AutomationId != key)
      {
        pin.AutomationId = key;
#if IOS
        _ = SetAppleArtworkAsync(pin, source, group.Pins.Count, key);
#else
        pin.Icon = source.HasArtist ? ImageSource.FromUri(new Uri(source.ImageUrl!)) : new FontImageSource { FontFamily = "MaterialIcons", Glyph = "\ue8d1", Color = Colors.White, Size = 60 };
#endif
      }
    }
    if (_pins.FirstOrDefault(pin => pin.VenueId == _focused) is { } focused)
    {
      portableSelection!.Center = new(focused.Latitude, focused.Longitude);
      portableSelection.Radius = (focused.HasArtist ? 41 : 36) * meters;
      portableSelection.IsVisible = true;
      if (portablePulse is null)
      {
        portablePulse = Dispatcher.CreateTimer();
        portablePulse.Interval = TimeSpan.FromMilliseconds(33);
        portablePulse.Tick += (_, _) =>
        {
          portablePulsePhase += 0.1;
          portableSelection.Stroke = Color.FromRgba(255, 56, 52, (int)(145 + 90 * Math.Sin(portablePulsePhase)));
        };
      }
      portablePulse.Start();
    }
    else
    {
      portablePulse?.Stop();
      portableSelection!.IsVisible = false;
    }
  }
}
#endif
