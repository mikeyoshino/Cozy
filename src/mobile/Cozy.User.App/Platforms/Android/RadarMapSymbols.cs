namespace Cozy.User.App.Features.Radar;

using Android.Gms.Maps;
using Android.Gms.Maps.Model;
using Android.Graphics.Drawables;
using Cozy.Mobile.Core.Map;
using Microsoft.Maui.Platform;
using AColor = Android.Graphics.Color;

internal sealed record RadarMarkerLayout(bool Enabled, RadarMarkerPlacement[] Markers, RadarCoordinate Center, double Radius);
internal sealed record RadarCoordinate(double Latitude, double Longitude);
internal sealed record RadarMarkerPlacement(Guid Id, double Latitude, double Longitude, int Width, int Height, int Orb, int Count);
internal sealed record RadarMarkerStyle(bool Artist, string? Photo, int Width, int Height, int Orb, int Count, bool Selected = false);

// The SDK composites these markers and the search circle with its street tiles.
// Markers remain in the SDK compositor while the user pans and zooms.
internal sealed class RadarMapSymbols(IMauiContext context, Action ready, Action<Guid> selected) : Java.Lang.Object, IOnMapReadyCallback, GoogleMap.IOnMapLoadedCallback, GoogleMap.IOnMarkerClickListener
{
  private readonly Dictionary<Guid, (Marker Marker, RadarMarkerStyle Style)> _venues = [];
  private readonly float _density = context.Context!.Resources!.DisplayMetrics!.Density;
  private GoogleMap? _map;
  private readonly Dictionary<Guid, List<MapPin>> _groups = [];
  private HashSet<Guid> _expanded = [];
  private float? _expandedZoom;
  private Guid? _focused;
  private Circle? _selection;
  private IDispatcherTimer? _pulse;
  private double _pulsePhase;
  private Marker? _user;
  private Circle? _boundary;
  public bool Ready => _map is not null;
  public bool TilesReady { get; private set; }

  public void OnMapReady(GoogleMap map)
  {
    _map = map;
    map.SetOnMapLoadedCallback(this);
    map.SetOnMarkerClickListener(this);
    ready();
  }

  public void OnMapLoaded()
  {
    TilesReady = true;
    ready();
  }

  public void Present(IReadOnlyList<MapPin> pins, double latitude, double longitude, double radiusKm, Guid? focused, double width)
  {
    if (_map is null) { return; }
    var zoom = _map.CameraPosition.Zoom;
    if (_expandedZoom is { } expandedZoom && zoom < expandedZoom - 0.4f)
    {
      _expanded.Clear();
      _expandedZoom = null;
    }
    else if (_expandedZoom.HasValue)
    {
      _expandedZoom = Math.Max(_expandedZoom.Value, zoom);
    }
    _focused = focused;
    var metersPerPixel = 156543.03392 * Math.Cos(latitude * Math.PI / 180) / Math.Pow(2, zoom);
    var canCluster = metersPerPixel * Math.Max(1, width - 24) / 2000 > 5;
    var points = new List<(MapPin Pin, double X, double Y)>();
    var separate = new List<RadarPinGroup>();
    foreach (var pin in RadarProjection.Place(pins, new(latitude, longitude), radiusKm, 1, 0).SelectMany(group => group.Pins).Where(pin => focused is null || pin.VenueId == focused))
    {
      using var geo = new LatLng(pin.Latitude, pin.Longitude);
      using var screen = _map.Projection.ToScreenLocation(geo);
      var x = screen.X / _density;
      var y = screen.Y / _density;
      if (_expanded.Contains(pin.VenueId)) { separate.Add(new(x, y, [pin])); }
      else { points.Add((pin, x, y)); }
    }
    var groups = RadarProjection.GroupProjected(points, canCluster && focused is null ? 63 : 0).Concat(separate).ToArray();
    _groups.Clear();
    var occupied = new List<(double X, double Y, int Diameter)>();
    var placements = groups.Select(group =>
    {
      var pin = group.Representative;
      _groups[pin.VenueId] = group.Pins;
      var orb = pin.HasArtist ? 70 : 60;
      using var source = new LatLng(pin.Latitude, pin.Longitude);
      using var screen = _map.Projection.ToScreenLocation(source);
      double originX = screen.X / _density, originY = screen.Y / _density;
      double x = originX, y = originY;
      // Nearby coordinates can coincide. Spread only their artwork so every venue remains tappable.
      for (var attempt = 0; attempt < 400 && occupied.Any(other =>
        Math.Pow(x - other.X, 2) + Math.Pow(y - other.Y, 2) < Math.Pow((orb + other.Diameter) / 2d + 6, 2)); attempt++)
      {
        var angle = attempt * 2.399963229728653;
        var distance = 12 * Math.Sqrt(attempt + 1);
        x = originX + Math.Cos(angle) * distance;
        y = originY + Math.Sin(angle) * distance;
      }
      occupied.Add((x, y, orb));
      using var displaced = new Android.Graphics.Point((int)(x * _density), (int)(y * _density));
      using var coordinate = _map.Projection.FromScreenLocation(displaced);
      return new RadarMarkerPlacement(pin.VenueId, coordinate.Latitude, coordinate.Longitude, orb + 8, orb + 8, orb, group.Pins.Count);
    }).ToArray();
    Update(new RadarMarkerLayout(true, placements, new(latitude, longitude), radiusKm), pins);
    UpdateSelection(pins.FirstOrDefault(pin => pin.VenueId == focused), metersPerPixel);
    if (focused.HasValue)
    {
      _user?.Visible = false;
      _boundary?.Visible = false;
    }
  }

  public bool OnMarkerClick(Marker marker)
  {
    var match = _venues.FirstOrDefault(pair => pair.Value.Marker.Id == marker.Id);
    if (match.Key == Guid.Empty || !_groups.TryGetValue(match.Key, out var members)) { return true; }
    if (members.Count == 1) { selected(match.Key); return true; }
    _expanded = members.Select(pin => pin.VenueId).ToHashSet();
    _expandedZoom = _map!.CameraPosition.Zoom;
    using var builder = new LatLngBounds.Builder();
    foreach (var pin in members)
    {
      using var point = new LatLng(pin.Latitude, pin.Longitude);
      builder.Include(point);
    }
    using var bounds = builder.Build();
    using var update = CameraUpdateFactory.NewLatLngBounds(bounds, (int)(64 * _density));
    _map!.AnimateCamera(update, 450, null);
    ready();
    return true;
  }

  public void Update(RadarMarkerLayout layout, IReadOnlyList<MapPin> pins)
  {
    if (_map is null)
    {
      return;
    }

    if (!layout.Enabled)
    {
      foreach (var item in _venues.Values)
      {
        item.Marker.Visible = false;
      }
      _user?.Visible = false;
      _boundary?.Visible = false;
      return;
    }

    UpdateSearchArea(layout.Center, layout.Radius);
    var sources = pins.ToDictionary(pin => pin.VenueId);
    var keep = new HashSet<Guid>();
    foreach (var placement in layout.Markers)
    {
      if (!sources.TryGetValue(placement.Id, out var pin))
      {
        continue;
      }
      keep.Add(placement.Id);
      var style = new RadarMarkerStyle(pin.HasArtist, pin.ImageUrl, placement.Width, placement.Height,
        placement.Orb, placement.Count, pin.VenueId == _focused);
      using var position = new LatLng(placement.Latitude, placement.Longitude);
      if (_venues.TryGetValue(pin.VenueId, out var existing) && existing.Style == style)
      {
        existing.Marker.Position = position;
        existing.Marker.Visible = true;
        continue;
      }

      existing.Marker?.Remove();
      existing.Marker?.Dispose();
      using var icon = RadarMarkerArtwork.Venue(style, _density, null);
      var marker = AddMarker(position, icon, 2);
      marker.Title = placement.Count > 1 ? RadarText.Get("VenueCount", placement.Count) : pin.Title;
      _venues[pin.VenueId] = (marker, style);
      if (style.Artist && Uri.TryCreate(style.Photo, UriKind.Absolute, out var uri) &&
          (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
      {
        _ = LoadPortraitAsync(pin.VenueId, marker, style, uri);
      }
    }
    foreach (var id in _venues.Keys.Where(id => !keep.Contains(id)).ToArray())
    {
      _venues[id].Marker.Remove();
      _venues[id].Marker.Dispose();
      _venues.Remove(id);
    }
  }

  private async Task LoadPortraitAsync(Guid id, Marker marker, RadarMarkerStyle style, Uri uri)
  {
    try
    {
      using var image = await ImageSource.FromUri(uri).GetPlatformImageAsync(context);
      if (image?.Value is BitmapDrawable { Bitmap: { } bitmap } &&
          _venues.TryGetValue(id, out var current) && current.Marker == marker)
      {
        using var software = OperatingSystem.IsAndroidVersionAtLeast(26) &&
          bitmap.GetConfig()?.Equals(Android.Graphics.Bitmap.Config.Hardware) == true
            ? bitmap.Copy(Android.Graphics.Bitmap.Config.Argb8888!, false)
            : null;
        using var artwork = RadarMarkerArtwork.Venue(style, _density, software ?? bitmap);
        marker.SetIcon(artwork);
      }
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine($"Radar portrait unavailable: {ex.GetType().Name}");
    }
  }

  private void UpdateSearchArea(RadarCoordinate center, double radiusKm)
  {
    using var point = new LatLng(center.Latitude, center.Longitude);
    if (_user is null)
    {
      using var icon = RadarMarkerArtwork.UserLocation(_density);
      _user = AddMarker(point, icon, 1);
    }
    _user.Position = point;
    _user.Visible = true;
    if (_boundary is null)
    {
      using var options = new CircleOptions();
      using var dash = new Dash(3 * _density);
      using var gap = new Gap(3 * _density);
      options.InvokeCenter(point);
      options.InvokeStrokeWidth(_density);
      options.InvokeStrokeColor(AColor.Argb(68, 255, 72, 64));
      options.InvokeStrokePattern([dash, gap]);
      _boundary = _map!.AddCircle(options);
    }
    _boundary.Center = point;
    _boundary.Radius = radiusKm * 1000;
    _boundary.Visible = true;
  }

  private void UpdateSelection(MapPin? pin, double metersPerPixel)
  {
    if (pin is null)
    {
      PauseAnimation();
      if (_selection is not null) { _selection.Visible = false; }
      return;
    }
    using var point = new LatLng(pin.Latitude, pin.Longitude);
    if (_selection is null)
    {
      using var options = new CircleOptions();
      options.InvokeCenter(point);
      options.InvokeStrokeWidth(2 * _density);
      options.InvokeFillColor(AColor.Transparent);
      _selection = _map!.AddCircle(options);
    }
    _selection.Center = point;
    _selection.Radius = (pin.HasArtist ? 41 : 36) * metersPerPixel;
    _selection.Visible = true;
    if (_pulse is null)
    {
      _pulse = context.Services.GetRequiredService<IDispatcher>().CreateTimer();
      _pulse.Interval = TimeSpan.FromMilliseconds(33);
      _pulse.Tick += (_, _) =>
      {
        if (_selection is null) { return; }
        _pulsePhase += 0.1;
        _selection.StrokeColor = AColor.Argb((int)(145 + 90 * Math.Sin(_pulsePhase)), 255, 56, 52);
      };
    }
    _pulse.Start();
  }

  public void PauseAnimation() { _pulse?.Stop(); }

  private Marker AddMarker(LatLng point, BitmapDescriptor icon, float order)
  {
    using var options = new MarkerOptions();
    options.SetPosition(point);
    options.SetIcon(icon);
    options.Anchor(0.5f, 0.5f);
    options.InvokeZIndex(order);
    return _map!.AddMarker(options)!;
  }

  public void Clear()
  {
    PauseAnimation();
    _selection?.Remove();
    _selection?.Dispose();
    _selection = null;
    foreach (var item in _venues.Values)
    {
      item.Marker.Remove();
      item.Marker.Dispose();
    }
    _venues.Clear();
    _user?.Remove();
    _user?.Dispose();
    _user = null;
    _boundary?.Remove();
    _boundary?.Dispose();
    _boundary = null;
    _map = null;
  }
}
