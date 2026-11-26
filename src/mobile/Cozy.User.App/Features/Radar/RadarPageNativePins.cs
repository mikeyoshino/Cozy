namespace Cozy.User.App.Features.Radar;

using MPowerKit.GoogleMaps;
using Cozy.Mobile.Core.Map;

public partial class RadarPage
{
  private bool _nativeMapReady;
  private bool _mapConfigured;
  private readonly GoogleMap MapView = new()
  {
    CompassEnabled = false,
    MapToolbarEnabled = false,
    ZoomControlsEnabled = false,
    InputTransparent = false,
  };
  private const string RadarMapStyle = """
    [
      {"elementType":"geometry","stylers":[{"color":"#121212"}]},
      {"featureType":"road","elementType":"geometry","stylers":[{"color":"#323232"}]},
      {"featureType":"water","elementType":"geometry","stylers":[{"color":"#080808"}]},
      {"elementType":"labels","stylers":[{"visibility":"off"}]},
      {"featureType":"road.highway.controlled_access","elementType":"labels.text","stylers":[{"visibility":"on"}]},
      {"featureType":"road.highway.controlled_access","elementType":"labels.text.fill","stylers":[{"color":"#777777"}]},
      {"featureType":"road.highway.controlled_access","elementType":"labels.text.stroke","stylers":[{"color":"#141414"}]}
    ]
    """;


  private void ConfigureMap()
  {
    if (!MapApiKey.IsConfigured()) { return; }
    MapView.MapStyleJson = RadarMapStyle;
    MapView.NativeMapReady += () =>
    {
      _nativeMapReady = true;
      FitSearchArea();
      QueueRender();
    };
    MapView.CameraIdle += _ => QueueRender();
    MapView.MapClick += _ => CloseSheet();
#if ANDROID
    ConfigureNativeSymbols();
#endif
    _mapConfigured = true;
    MapHost.Children.Add(MapView);
  }

  private float SearchZoom(double radius)
  {
    var usable = Math.Max(100, Math.Min(Width - 24, Height - 190));
    var metersPerPixel = 2000 * radius / usable;
    return (float)Math.Clamp(Math.Log2(156543.03392 * Math.Cos(_viewModel.Center.Latitude * Math.PI / 180) / metersPerPixel), 2, 20);
  }

  private void FitSearchArea()
  {
    if (!_nativeMapReady || Width <= 0 || _focused.HasValue) { return; }
    MapView.Padding = new Thickness(0, 60, 0, 110);
    _ = MapView.AnimateCamera(CameraUpdateFactory.NewLatLngZoom(new Point(_viewModel.Center.Latitude, _viewModel.Center.Longitude), SearchZoom(_viewModel.RadiusKm)), 350);
  }

  private void FocusVenue(Guid id)
  {
    if (!_nativeMapReady || _pins.FirstOrDefault(pin => pin.VenueId == id) is not { } pin) { return; }
    MapView.Padding = new Thickness(0, 0, 0, Math.Min(Height * 0.56, 480));
    _ = MapView.AnimateCamera(CameraUpdateFactory.NewLatLngZoom(new Point(pin.Latitude, pin.Longitude), 16), 450);
  }

  private void UpdateNativePins()
  {
#if ANDROID
    if (_mapSymbols?.Ready == true)
    {
      _mapSymbols.Present(_pins, _viewModel.Center.Latitude, _viewModel.Center.Longitude, _viewModel.RadiusKm, _focused, Width);
    }
#else
    UpdatePortablePins();
#endif
  }
}
