namespace Cozy.User.App.Features.Radar;

using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Map;

/// <summary>The north-up radar shown when a native basemap is unavailable.</summary>
public sealed class FallbackMapView : ContentView
{
  private readonly RadarFallbackMapDrawable _drawable = new();
  private readonly GraphicsView _canvas;
  private readonly RadarMarkerLayer _pinLayer = new();
  private IReadOnlyList<MapPin> _pins = [];
  private HashSet<Guid> _visibleIds = [];
  private GeoPoint _center = RadarDefaults.Thonglor;
  private double _radiusKm = RadarDefaults.DefaultRadiusKm;
  private MapPin? _focusedPin;
  private long _lastPinTapTicks = -1000;
  private Point _panOrigin;

  public FallbackMapView()
  {
    _canvas = new GraphicsView { Drawable = _drawable, InputTransparent = true };
    var root = new Grid { IsClippedToBounds = true, Children = { _canvas, _pinLayer } };
    var pan = new PanGestureRecognizer();
    pan.PanUpdated += OnPanUpdated;
    root.GestureRecognizers.Add(pan);
    _pinLayer.GroupTapped += (_, group) =>
    {
      _lastPinTapTicks = Environment.TickCount64;
      if (group.Pins.Count == 1)
      {
        PinTapped?.Invoke(this, group.Pins[0].VenueId);
      }
      else
      {
        GroupTapped?.Invoke(this, group.Pins);
      }
    };
    var mapTap = new TapGestureRecognizer();
    mapTap.Tapped += (_, _) =>
    {
      if (Environment.TickCount64 - _lastPinTapTicks > 300)
      {
        MapTapped?.Invoke(this, EventArgs.Empty);
      }
    };
    root.GestureRecognizers.Add(mapTap);
    Content = root;
    SizeChanged += (_, _) => LayoutPins();
  }

  public event EventHandler<Guid>? PinTapped;
  public event EventHandler<IReadOnlyList<MapPin>>? GroupTapped;
  public event EventHandler? MapTapped;
  internal PointF PanOffset => _drawable.PanOffset;

  public void SetAnimationActive(bool active) => _pinLayer.SetActive(active);

  public void SetCenter(double latitude, double longitude)
  {
    _center = new GeoPoint(latitude, longitude);
    SetPanOffset(0, 0);
    LayoutPins();
  }

  private void OnPanUpdated(object? sender, PanUpdatedEventArgs e)
  {
    if (_focusedPin is not null)
    {
      return;
    }
    if (e.StatusType == GestureStatus.Started)
    {
      _panOrigin = new Point(_pinLayer.TranslationX, _pinLayer.TranslationY);
    }
    else if (e.StatusType == GestureStatus.Running)
    {
      SetPanOffset(_panOrigin.X + e.TotalX, _panOrigin.Y + e.TotalY);
    }
  }

  internal void SetPanOffset(double x, double y)
  {
    _pinLayer.TranslationX = _focusedPin is null ? x : 0;
    _pinLayer.TranslationY = _focusedPin is null ? y : 0;
    _drawable.PanOffset = new PointF((float)x, (float)y);
    _canvas.Invalidate();
  }

  public void SetRadius(double radiusKm)
  {
    if (_radiusKm != radiusKm)
    {
      _radiusKm = radiusKm;
      SetPanOffset(0, 0);
      LayoutPins();
    }
  }

  public void SetSampleLocation(bool isSampleLocation)
  {
    _drawable.IsSampleLocation = isSampleLocation;
    _canvas.Invalidate();
  }

  public void SetPins(IReadOnlyList<MapPin> pins, HashSet<Guid> visibleIds)
  {
    _pins = pins;
    _visibleIds = visibleIds;
    LayoutPins();
  }

  public void SetPinVisibility(HashSet<Guid> visibleIds)
  {
    if (!_visibleIds.SetEquals(visibleIds))
    {
      _visibleIds = visibleIds;
      LayoutPins();
    }
  }

  public void SetSelected(MapPin? pin)
  {
    if (_focusedPin != pin)
    {
      _focusedPin = pin;
      SetPanOffset(_drawable.PanOffset.X, _drawable.PanOffset.Y);
      LayoutPins();
    }
  }

  private void LayoutPins()
  {
    if (Width <= 0 || Height <= 0)
    {
      return;
    }

    var center = new PointF((float)(Width / 2), (float)(Height / 2));
    var radius = RadarProjection.DisplayRadius(Width, Height);

    _drawable.Center = center;
    _drawable.Width = (float)Width;
    _drawable.Height = (float)Height;
    _drawable.CircleRadius = (float)radius;
    _drawable.StreetZoom = (float)(RadarDefaults.DefaultRadiusKm / _radiusKm);
    _pinLayer.ClearMarkers();

    if (_focusedPin is { } focused)
    {
      var projected = RadarProjection.Place([focused], _center, RadarDefaults.MaxRadiusKm,
        radius * RadarDefaults.MaxRadiusKm / RadarDefaults.DefaultRadiusKm, 0).FirstOrDefault();
      _drawable.StreetFocus = new PointF(center.X + (float)(projected?.X ?? 0), center.Y + (float)(projected?.Y ?? 0));
      center.Y = (float)(Height * RadarProjection.DetailCenterHeightFraction);
      _drawable.Center = center;
      _pinLayer.ShowFocusedVenue(focused, center.X, center.Y);
      _canvas.Invalidate();
      return;
    }

    _drawable.StreetFocus = null;
    var groups = RadarProjection.Place(_pins.Where(pin => _visibleIds.Contains(pin.VenueId)),
      _center, _radiusKm, radius, _radiusKm > 5 ? RadarMarkerLayer.GroupSpacing : 0);
    foreach (var group in groups)
    {
      // Each dot is the venue location. Its touch badge needs room above the user even at the smallest radius.
      var badgeX = group.X;
      var badgeOffset = RadarMarkerLayer.Size(group) / 2 + 8;
      var badgeY = group.Y - badgeOffset;
      var length = Math.Sqrt(badgeX * badgeX + badgeY * badgeY);
      var limit = Math.Max(badgeOffset, radius - RadarMarkerLayer.Size(group) / 2 - 2);
      if (length > limit)
      {
        badgeX *= limit / length;
        badgeY *= limit / length;
      }

      var badge = new PointF(center.X + (float)badgeX, center.Y + (float)badgeY);
      _pinLayer.AddMarker(group, badge.X, badge.Y, null);
    }

    _pinLayer.ShowUserLocation(center.X, center.Y);
    _canvas.Invalidate();
  }
}

/// <summary>Paints the stylized paper map, the radius circle and venue anchors.</summary>
internal sealed class RadarFallbackMapDrawable : IDrawable
{
  public PointF Center { get; set; }
  public PointF PanOffset { get; set; }
  public PointF? StreetFocus { get; set; }
  public float StreetZoom { get; set; } = 1;

  public float CircleRadius { get; set; }

  public float Width { get; set; }

  public float Height { get; set; }


  public bool IsSampleLocation { get; set; } = true;

  public void Draw(ICanvas canvas, RectF dirtyRect)
  {
    if (Width <= 0 || Height <= 0)
    {
      return;
    }

    DrawBase(canvas);
    canvas.SaveState();
    const float detailZoom = 3f;
    var zoom = StreetFocus.HasValue ? Math.Max(detailZoom, StreetZoom * detailZoom) : StreetZoom;
    var focus = StreetFocus ?? Center;
    var pan = StreetFocus.HasValue ? PointF.Zero : PanOffset;
    var offset = new PointF(Center.X + pan.X - focus.X * zoom, Center.Y + pan.Y - focus.Y * zoom);
    canvas.Translate(offset.X, offset.Y);
    canvas.Scale(zoom, zoom);
    DrawStreetTiles(canvas, offset, zoom);

    if (IsSampleLocation && !StreetFocus.HasValue)
    {
      DrawAreaLabel(canvas, "THONG LOR", 0.06f, 0.10f, HorizontalAlignment.Left);
      DrawAreaLabel(canvas, "EKKAMAI", 0.94f, 0.72f, HorizontalAlignment.Right);
    }

    canvas.RestoreState();
    if (StreetFocus.HasValue)
    {
      DrawCaption(canvas);
      return;
    }

    canvas.SaveState();
    canvas.Translate(pan.X, pan.Y);
    DrawRadius(canvas);
    canvas.RestoreState();
    DrawCaption(canvas);
  }

  private void DrawStreetTiles(ICanvas canvas, PointF offset, float zoom)
  {
    var left = (int)Math.Floor(-offset.X / (Width * zoom));
    var top = (int)Math.Floor(-offset.Y / (Height * zoom));
    var right = (int)Math.Ceiling((Width - offset.X) / (Width * zoom));
    var bottom = (int)Math.Ceiling((Height - offset.Y) / (Height * zoom));
    for (var row = top; row < bottom; row++)
    {
      for (var column = left; column < right; column++)
      {
        canvas.SaveState();
        canvas.Translate(column * Width, row * Height);
        canvas.ClipRectangle(0, 0, Width, Height);
        // Mirror adjacent tiles so streets meet at their shared edges.
        var mirrorX = (column & 1) != 0;
        var mirrorY = (row & 1) != 0;
        canvas.Translate(mirrorX ? Width : 0, mirrorY ? Height : 0);
        canvas.Scale(mirrorX ? -1 : 1, mirrorY ? -1 : 1);
        DrawBlocks(canvas);
        DrawStreets(canvas);
        canvas.RestoreState();
      }
    }
  }

  private void DrawBase(ICanvas canvas)
  {
    canvas.FillColor = Color.FromArgb("#101010");
    canvas.FillRectangle(0, 0, Width, Height);
  }

  private void DrawBlocks(ICanvas canvas)
  {
    canvas.FillColor = Color.FromArgb("#1b1b1b");
    canvas.FillRoundedRectangle(Width * 0.03f, Height * 0.04f, Width * 0.20f, Height * 0.13f, 7);
    canvas.FillRoundedRectangle(Width * 0.70f, Height * 0.30f, Width * 0.27f, Height * 0.20f, 12);
    canvas.FillRoundedRectangle(Width * 0.24f, Height * 0.52f, Width * 0.17f, Height * 0.09f, 8);
  }

  private void DrawStreets(ICanvas canvas)
  {
    canvas.StrokeLineCap = LineCap.Butt;

    canvas.StrokeColor = Color.FromArgb("#252525");
    canvas.StrokeSize = 13;
    canvas.DrawLine(-Width * 0.05f, Height * 0.20f, Width * 1.05f, Height * 0.30f);
    canvas.DrawLine(-Width * 0.05f, Height * 0.52f, Width * 1.05f, Height * 0.64f);
    canvas.DrawLine(Width * 0.16f, -Height * 0.05f, Width * 0.34f, Height * 1.05f);
    canvas.DrawLine(Width * 0.62f, -Height * 0.05f, Width * 0.79f, Height * 1.05f);

    canvas.StrokeSize = 6;
    canvas.DrawLine(-Width * 0.05f, Height * 0.39f, Width * 1.05f, Height * 0.45f);
    canvas.DrawLine(Width * 0.40f, -Height * 0.05f, Width * 0.58f, Height * 1.05f);

    // The pale diagonal expressway of the mock.
    canvas.StrokeColor = Color.FromArgb("#383838");
    canvas.StrokeSize = 4;
    canvas.StrokeDashPattern = [5, 4];
    canvas.DrawLine(-Width * 0.05f, Height * 0.78f, Width * 1.05f, Height * 0.04f);
    canvas.StrokeDashPattern = Array.Empty<float>();

    canvas.StrokeColor = Color.FromArgb("#303030");
    canvas.StrokeSize = 16;
    canvas.DrawLine(-Width * 0.07f, Height * 0.82f, Width * 1.05f, Height * 0.07f);
  }

  private void DrawAreaLabel(ICanvas canvas, string text, float relativeX, float relativeY, HorizontalAlignment alignment)
  {
    canvas.FontColor = Color.FromArgb("#9B9B98");
    canvas.FontSize = 10;
    canvas.DrawString(text, Width * relativeX, Height * relativeY, alignment);
  }

  private void DrawRadius(ICanvas canvas)
  {
    var radius = CircleRadius;

    canvas.FillColor = Colors.Transparent;
    canvas.FillCircle(Center.X, Center.Y, radius);

    canvas.StrokeColor = Color.FromArgb("#ff3834").WithAlpha(0.75f);
    canvas.StrokeSize = 1.4f;
    canvas.StrokeDashPattern = [6, 4];
    canvas.DrawCircle(Center.X, Center.Y, radius);
    canvas.StrokeDashPattern = Array.Empty<float>();
  }

  private void DrawCaption(ICanvas canvas)
  {
    var caption = IsSampleLocation ? "แผนที่จำลอง · ตำแหน่งตัวอย่าง" : "แผนที่จำลอง";
    canvas.FontColor = Color.FromArgb("#88888D");
    canvas.FontSize = 10.5f;
    canvas.DrawString(caption, 16, Height - 18, HorizontalAlignment.Left);
  }
}
