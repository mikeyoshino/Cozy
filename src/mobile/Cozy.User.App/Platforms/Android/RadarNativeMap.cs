namespace Cozy.User.App.Features.Radar;

public partial class RadarPage
{
  private RadarMapSymbols? _mapSymbols;
  private void ConfigureNativeSymbols()
  {
    MapView.NativeMapReady += () =>
    {
      if (MapView.Handler?.PlatformView is Android.Gms.Maps.MapView map)
      {
        _mapSymbols = new RadarMapSymbols(MapView.Handler.MauiContext!, QueueRender,
          id => PinSelected?.Invoke(this, id));
        map.GetMapAsync(_mapSymbols);
      }
    };
    MapView.HandlerChanging += (_, _) => { _mapSymbols?.Clear(); _mapSymbols = null; };
  }
}
