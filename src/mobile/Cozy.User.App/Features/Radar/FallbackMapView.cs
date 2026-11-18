namespace Cozy.User.App.Features.Radar;

using System;
using Cozy.Mobile.Core.Location;
using Cozy.User.App.Animations;
using Microsoft.Maui.Controls.Shapes;

/// <summary>One event drawn as a photo pin on the keyless fallback map.</summary>
/// <param name="EventId">The radar event id the pin selects.</param>
/// <param name="ArtistName">Bold first line of the pin label.</param>
/// <param name="VenueName">Second line of the pin label.</param>
/// <param name="MetaText">Third line: time and price.</param>
/// <param name="ImageUrl">Artist photo, or null for a placeholder tile.</param>
/// <param name="Latitude">Venue latitude, used for the stylized layout.</param>
/// <param name="Longitude">Venue longitude, used for the stylized layout.</param>
public sealed record FallbackMapPin(
  Guid EventId,
  string ArtistName,
  string VenueName,
  string MetaText,
  string? ImageUrl,
  double Latitude,
  double Longitude);

/// <summary>
/// The stylized map layer shown when the native Google map cannot render (no API key on this machine).
/// </summary>
/// <remarks>
/// It is a display-only stand-in for the mock's map: a soft paper base with pale blocks and white street
/// bands (drawn), a dashed search-radius circle, the user dot, the area labels, and the real events as
/// white-bordered photo pins.
/// <para>
/// Pin placement comes from a local projection of each venue around the radar centre
/// (<c>east = Δlng · kmPerDegLng</c>, <c>south = Δlat · 111</c>): the east/west offset picks the pin's
/// column and the north/south offset orders it down that column, so a venue east of the centre still sits
/// on the right and a northern venue sits above a southern one. A literal projection cannot be used
/// verbatim at 1:1 scale: every seeded Thonglor venue is within 1.3 km of the centre while the default
/// radius is 5 km, so all six pins would stack into one illegible clump. The columns are a legibility
/// arrangement on top of the projection, which is honest for a layer that labels itself <c>แผนที่จำลอง</c>.
/// </para>
/// <para>
/// The layer is full-bleed now, so it needs to know how much of the page the selection sheet covers:
/// <see cref="SetSheetFraction"/> compresses the pins into the still-visible band and animates them there,
/// and a selected pin grows slightly and reveals its label while the rest stay photo-only.
/// </para>
/// </remarks>
public sealed class FallbackMapView : ContentView
{
  private const double PinSize = 56;

  private const double PinLabelWidth = 92;

  private const double PinLabelGap = 7;

  /// <summary>Vertical room kept free for the floating title pill and the round glass buttons.</summary>
  private const double TopReserve = 112;

  /// <summary>Vertical room kept free for the "N งานในรัศมีนี้" pill while no sheet is open.</summary>
  private const double BottomPillReserve = 92;

  /// <summary>Mirrors the selection sheet's 44% share of the page (see RadarPage).</summary>
  private const double SheetFractionOfPage = 0.44;

  private readonly GraphicsView _canvas;

  private readonly AbsoluteLayout _pinLayer;

  private readonly Grid _root;

  private readonly RadarFallbackMapDrawable _drawable = new();

  private readonly Dictionary<Guid, PinView> _pinViews = new();

  private IReadOnlyList<FallbackMapPin> _pins = [];

  private double _centerLatitude = RadarDefaults.Thonglor.Latitude;

  private double _centerLongitude = RadarDefaults.Thonglor.Longitude;

  private double _radiusKm = RadarDefaults.DefaultRadiusKm;

  private double _displayedRadiusKm = RadarDefaults.DefaultRadiusKm;

  private double _circleBaseRadius;

  private double _circleMaxRadius;

  private readonly HashSet<Guid> _visibleIds = [];

  private double _laidOutWidth = -1;

  private double _laidOutHeight = -1;

  private double _sheetFraction;

  private Guid? _selectedEventId;

  private bool _isSampleLocation = true;

  private long _lastPinTapTicks;

  private int _radiusAnimationVersion;

  public FallbackMapView()
  {
    _canvas = new GraphicsView { Drawable = _drawable };
    _pinLayer = new AbsoluteLayout();
    _root = new Grid { Children = { _canvas, _pinLayer } };
    Content = _root;

    // A tap on the empty map (not on a pin) is used by the page to dismiss the selection sheet. The pin
    // layer sits above the canvas and also needs the recognizer, otherwise it swallows empty-area taps.
    var rootTap = new TapGestureRecognizer();
    rootTap.Tapped += OnMapTapped;
    _root.GestureRecognizers.Add(rootTap);

    var layerTap = new TapGestureRecognizer();
    layerTap.Tapped += OnMapTapped;
    _pinLayer.GestureRecognizers.Add(layerTap);
  }

  /// <summary>Raised when the user taps a photo pin.</summary>
  public event EventHandler<Guid>? PinTapped;

  /// <summary>Raised when the user taps the map background (not a pin).</summary>
  public event EventHandler? MapTapped;

  /// <summary>Shares the centre the radar view model is searching around.</summary>
  public void SetCenter(double latitude, double longitude)
  {
    _centerLatitude = latitude;
    _centerLongitude = longitude;
    LayoutPins(animate: false);
  }

  /// <summary>Shares the search radius; the drawn ring snaps to it (used when the drag settles).</summary>
  public void SetRadius(double radiusKm)
  {
    _radiusKm = radiusKm;
    _displayedRadiusKm = radiusKm;
    LayoutPins(animate: false);
    UpdateCircleRadius();
  }

  /// <summary>
  /// Animates the drawn dashed ring to a new radius while the user drags the slider. The ring is tweened
  /// frame by frame from its current value, so a long drag reads as one continuous grow/shrink.
  /// </summary>
  public void AnimateRadius(double radiusKm)
  {
    _radiusKm = radiusKm;
    var version = ++_radiusAnimationVersion;

    CozyMotion.Fire(async () =>
    {
      var from = _displayedRadiusKm;
      var start = Environment.TickCount64;

      while (true)
      {
        var progress = Math.Min(1, (Environment.TickCount64 - start) / (double)CozyMotion.Base);
        var eased = CozyMotion.Soft.Ease(progress);

        if (version != _radiusAnimationVersion)
        {
          return;
        }

        _displayedRadiusKm = from + ((radiusKm - from) * eased);
        UpdateCircleRadius();

        if (progress >= 1)
        {
          _displayedRadiusKm = radiusKm;
          UpdateCircleRadius();
          return;
        }

        await Task.Delay(16);
      }
    });
  }

  /// <summary>Snaps the drawn ring back to the applied radius after a cancelled preview.</summary>
  public void RevertRadius(double radiusKm)
  {
    ++_radiusAnimationVersion;
    _radiusKm = radiusKm;
    _displayedRadiusKm = radiusKm;
    UpdateCircleRadius();
  }

  /// <summary>Tells the layer whether the radar centre is the real device position or the sample point.</summary>
  public void SetSampleLocation(bool isSampleLocation)
  {
    _isSampleLocation = isSampleLocation;
    LayoutPins(animate: false);
  }

  /// <summary>Rebuilds the photo pins from the current radar results.</summary>
  public void SetPins(IReadOnlyList<FallbackMapPin> pins)
  {
    ArgumentNullException.ThrowIfNull(pins);

    _pins = pins;
    _visibleIds.Clear();

    foreach (var pin in pins)
    {
      _visibleIds.Add(pin.EventId);
    }

    LayoutPins(animate: false);
  }

  /// <summary>
  /// Applies the client-side radius filter to the pins already on the layer. Leaving pins scale+fade out
  /// first and are then hidden; arriving pins are laid out in their final place and stagger in.
  /// </summary>
  public void SetPinVisibility(IReadOnlyCollection<Guid> visibleEventIds, bool animate)
  {
    ArgumentNullException.ThrowIfNull(visibleEventIds);

    var target = new HashSet<Guid>(visibleEventIds);

    if (target.SetEquals(_visibleIds))
    {
      return;
    }

    var exiting = _visibleIds.Where(id => !target.Contains(id)).ToHashSet();
    var entering = target.Where(id => !_visibleIds.Contains(id)).ToList();
    _visibleIds.Clear();
    _visibleIds.UnionWith(target);

    var enteringIndex = 0;

    foreach (var (eventId, view) in _pinViews)
    {
      var isVisible = target.Contains(eventId);
      var scaleWhenSelected = eventId == _selectedEventId ? 1.08 : 1;

      if (isVisible && entering.Contains(eventId))
      {
        // Enter with a stagger so a filtered burst of pins reads as a cascade, not a pop.
        var delay = Math.Min(enteringIndex++, 6) * 25;

        if (!animate)
        {
          view.Row.IsVisible = true;
          view.Row.Opacity = 1;
          view.Frame.Scale = scaleWhenSelected;
          continue;
        }

        view.Row.IsVisible = true;
        view.Row.Opacity = 0;
        view.Frame.Scale = 0.85;
        CozyMotion.Fire(async () =>
        {
          await Task.Delay(delay);
          await Task.WhenAll(
            view.Row.FadeToAsync(1, 220, CozyMotion.Enter),
            view.Frame.ScaleToAsync(scaleWhenSelected, 220, CozyMotion.Enter));
        });
        continue;
      }

      if (!isVisible && exiting.Contains(eventId))
      {
        if (!animate)
        {
          view.Row.IsVisible = false;
          view.Row.Opacity = 1;
          view.Frame.Scale = scaleWhenSelected;
          continue;
        }

        CozyMotion.Fire(async () =>
        {
          await Task.WhenAll(
            view.Row.FadeToAsync(0, 180, CozyMotion.Exit),
            view.Frame.ScaleToAsync(0.7, 180, CozyMotion.Exit));
          view.Row.IsVisible = false;
          view.Row.Opacity = 1;
          view.Frame.Scale = scaleWhenSelected;
        });
        continue;
      }

      if (!isVisible)
      {
        view.Row.IsVisible = false;
        view.Row.Opacity = 0;
      }
    }
  }

  /// <summary>
  /// Tells the layer how much of the page the selection sheet covers (0 = closed) so the pins can move
  /// into the visible band instead of hiding behind the sheet.
  /// </summary>
  public void SetSheetFraction(double fraction)
  {
    var clamped = Math.Clamp(fraction, 0, SheetFractionOfPage);
    LayoutPins(animate: true, sheetFraction: clamped);
  }

  /// <summary>Highlights the pin that owns the open selection sheet and reveals its label.</summary>
  public void SetSelected(Guid? eventId)
  {
    if (_selectedEventId == eventId)
    {
      return;
    }

    var previous = _selectedEventId;
    _selectedEventId = eventId;
    ApplySelection(previous, animate: true);
  }

  protected override void OnSizeAllocated(double width, double height)
  {
    base.OnSizeAllocated(width, height);

    if (width <= 0 || height <= 0)
    {
      return;
    }

    if (Math.Abs(width - _laidOutWidth) < 0.5 && Math.Abs(height - _laidOutHeight) < 0.5)
    {
      return;
    }

    _laidOutWidth = width;
    _laidOutHeight = height;
    LayoutPins(animate: false);
  }

  private void OnMapTapped(object? sender, TappedEventArgs e)
  {
    // Pin taps are handled by the pin's own recognizer; a tap that also reaches the map within the guard
    // window is the same gesture bubbling up, not a tap on the empty map.
    if (Environment.TickCount64 - _lastPinTapTicks < 300)
    {
      return;
    }

    MapTapped?.Invoke(this, EventArgs.Empty);
  }

  private void OnPinTapped(Guid eventId)
  {
    _lastPinTapTicks = Environment.TickCount64;
    PinTapped?.Invoke(this, eventId);
  }

  private void LayoutPins(bool animate, double? sheetFraction = null)
  {
    if (_laidOutWidth <= 0 || _laidOutHeight <= 0)
    {
      return;
    }

    // Remember where the pins were so the sheet opening can glide them into the visible band instead of
    // teleporting them.
    var previousPositions = new Dictionary<Guid, double>(_pinViews.Count);

    foreach (var (eventId, view) in _pinViews)
    {
      previousPositions[eventId] = AbsoluteLayout.GetLayoutBounds(view.Row).Y;
    }

    if (sheetFraction is { } fraction)
    {
      _sheetFraction = fraction;
    }

    var visibleHeight = Math.Max(220, _laidOutHeight * (1 - _sheetFraction));
    var bottomReserve = _sheetFraction > 0 ? 18 : BottomPillReserve;

    var top = TopReserve;
    var bottom = Math.Max(top + 120, visibleHeight - bottomReserve);
    var centerX = (float)(_laidOutWidth / 2);
    var centerY = (float)((top + bottom) / 2);

    // The dashed ring is illustrative, but it must still read as "this is the radius I picked": scale it
    // with the radius around the 5 km default and cap it so a 10 km ring stays inside the map band.
    _circleBaseRadius = Math.Min(_laidOutWidth * 0.34, (bottom - top) * 0.44);
    _circleMaxRadius = Math.Min(_laidOutWidth * 0.46, (bottom - top) * 0.50);

    _drawable.Center = new PointF(centerX, centerY);
    _drawable.VisibleHeight = (float)visibleHeight;
    _drawable.Width = (float)_laidOutWidth;
    _drawable.Height = (float)_laidOutHeight;
    _drawable.IsSampleLocation = _isSampleLocation;
    _drawable.RadiusKm = (float)_radiusKm;
    UpdateCircleRadius();

    _pinLayer.Children.Clear();
    _pinViews.Clear();

    if (_pins.Count > 0)
    {
      var projected = ProjectPins();

      // Split the results into two balanced columns, west of the centre first, then order each column
      // from north to south. Balancing keeps every pin legible even when all venues sit on the same side
      // of the centre; the projection order still decides which pin ends up where.
      var ordered = projected.OrderBy(pin => pin.East).ToList();
      var westCount = (ordered.Count + 1) / 2;
      var westColumn = ordered.Take(westCount).OrderBy(pin => pin.South).ToList();
      var eastColumn = ordered.Skip(westCount).OrderBy(pin => pin.South).ToList();

      PlaceColumn(westColumn, (float)(_laidOutWidth * 0.185), labelLeft: false, top, bottom);
      PlaceColumn(eastColumn, (float)(_laidOutWidth * 0.815), labelLeft: true, top, bottom);
    }

    ApplySelection(previous: null, animate: false);

    // The client-side radius filter survives a layout pass (rotate, sheet open/close).
    foreach (var (eventId, view) in _pinViews)
    {
      var isVisible = _visibleIds.Contains(eventId);
      view.Row.IsVisible = isVisible && view.Row.Opacity > 0;
      view.Row.Opacity = isVisible ? 1 : 0;
    }

    if (!animate || previousPositions.Count == 0)
    {
      return;
    }

    foreach (var (eventId, view) in _pinViews)
    {
      if (!previousPositions.TryGetValue(eventId, out var previousY))
      {
        continue;
      }

      var delta = previousY - AbsoluteLayout.GetLayoutBounds(view.Row).Y;

      if (Math.Abs(delta) < 1)
      {
        continue;
      }

      view.Row.TranslationY = delta;
      CozyMotion.Fire(async () =>
      {
        view.Row.CancelAnimations();
        await view.Row.TranslateToAsync(0, 0, CozyMotion.Base + 40, CozyMotion.Enter);
      });
    }
  }

  /// <summary>
  /// Lays one column's pins from north to south between the floating controls and the sheet.
  /// </summary>
  private void PlaceColumn(
    IReadOnlyList<ProjectedPin> pins,
    float columnX,
    bool labelLeft,
    double top,
    double bottom)
  {
    if (pins.Count == 0)
    {
      return;
    }

    for (var index = 0; index < pins.Count; index++)
    {
      var y = pins.Count <= 1
        ? (top + bottom) / 2
        : top + ((bottom - top) * index / (pins.Count - 1));

      var x = columnX + ((index % 2 == 0) ? 4 : -4);

      _pinLayer.Children.Add(BuildPinRow(pins[index].Pin, x, (float)y, labelLeft));
    }
  }

  private List<ProjectedPin> ProjectPins()
  {
    // Longitude degrees shrink with latitude; 111.32 km per degree is exact enough for a 10 km radar.
    var kmPerDegreeLongitude = 111.32 * Math.Cos(ToRadians(_centerLatitude));
    var projected = new List<ProjectedPin>(_pins.Count);

    foreach (var pin in _pins)
    {
      var east = (pin.Longitude - _centerLongitude) * kmPerDegreeLongitude;
      var south = (_centerLatitude - pin.Latitude) * 111.32;
      projected.Add(new ProjectedPin(pin, east, south));
    }

    return projected;
  }

  private View BuildPinRow(FallbackMapPin pin, float pinX, float pinY, bool labelLeft)
  {
    var frame = BuildPinFrame(pin);
    var labels = BuildPinLabels(pin, labelLeft);

    var row = new HorizontalStackLayout { Spacing = PinLabelGap };

    if (labelLeft)
    {
      row.Children.Add(labels);
      row.Children.Add(frame);
    }
    else
    {
      row.Children.Add(frame);
      row.Children.Add(labels);
    }

    // The pin centre has to land on the projected point, whatever the label side is.
    var rowWidth = PinLabelWidth + PinLabelGap + PinSize;
    var rowX = labelLeft ? pinX - (float)(rowWidth - (PinSize / 2)) : pinX - (float)(PinSize / 2);
    var rowY = pinY - (float)(PinSize / 2);

    AbsoluteLayout.SetLayoutBounds(row, new Rect(rowX, rowY, AbsoluteLayout.AutoSize, AbsoluteLayout.AutoSize));

    _pinViews[pin.EventId] = new PinView(row, frame, labels);
    return row;
  }

  private Border BuildPinFrame(FallbackMapPin pin)
  {
    var photo = new Border
    {
      StrokeThickness = 0,
      StrokeShape = new RoundRectangle { CornerRadius = 10 },
      BackgroundColor = Color.FromArgb("#252529"),
      Content = new Image { Aspect = Aspect.AspectFill },
    };

    if (Uri.TryCreate(pin.ImageUrl, UriKind.Absolute, out var imageUri))
    {
      ((Image)photo.Content).Source = ImageSource.FromUri(imageUri);
    }

    var frame = new Border
    {
      WidthRequest = PinSize,
      HeightRequest = PinSize,
      Padding = 1,
      BackgroundColor = Colors.White,
      Stroke = Colors.White,
      StrokeThickness = 2,
      StrokeShape = new RoundRectangle { CornerRadius = 13 },
      Content = photo,
      Shadow = new Shadow
      {
        Brush = new SolidColorBrush(Color.FromRgba(40, 49, 59, 28)),
        Radius = 6,
        Offset = new Point(0, 2),
      },
    };

    var tap = new TapGestureRecognizer();
    tap.Tapped += (_, _) => OnPinTapped(pin.EventId);
    frame.GestureRecognizers.Add(tap);

    return frame;
  }

  private View BuildPinLabels(FallbackMapPin pin, bool labelLeft)
  {
    var alignment = labelLeft ? TextAlignment.End : TextAlignment.Start;

    var labels = new VerticalStackLayout
    {
      WidthRequest = PinLabelWidth,
      Spacing = 0,
      Margin = new Thickness(0, 4, 0, 0),
      Opacity = 0,
      TranslationY = 5,
      InputTransparent = true,
      Children =
      {
        new Label
        {
          Text = pin.ArtistName,
          FontFamily = "GoogleSansBold",
          FontSize = 10,
          TextColor = Color.FromArgb("#161616"),
          MaxLines = 1,
          LineBreakMode = LineBreakMode.TailTruncation,
          HorizontalTextAlignment = alignment,
        },
        new Label
        {
          Text = pin.VenueName,
          FontFamily = "GoogleSans",
          FontSize = 9,
          TextColor = Color.FromArgb("#4A4C52"),
          MaxLines = 1,
          LineBreakMode = LineBreakMode.TailTruncation,
          HorizontalTextAlignment = alignment,
        },
        new Label
        {
          Text = pin.MetaText,
          FontFamily = "GoogleSans",
          FontSize = 8.5,
          TextColor = Color.FromArgb("#72767C"),
          MaxLines = 1,
          LineBreakMode = LineBreakMode.TailTruncation,
          HorizontalTextAlignment = alignment,
        },
      },
    };

    var tap = new TapGestureRecognizer();
    tap.Tapped += (_, _) => OnPinTapped(pin.EventId);
    labels.GestureRecognizers.Add(tap);

    return labels;
  }

  private void ApplySelection(Guid? previous, bool animate)
  {
    foreach (var (eventId, view) in _pinViews)
    {
      var isSelected = eventId == _selectedEventId;

      if (!animate)
      {
        ApplyPinState(view, isSelected);
        continue;
      }

      if (eventId == _selectedEventId || eventId == previous)
      {
        AnimatePin(view, isSelected);
      }
      else
      {
        ApplyPinState(view, isSelected);
      }
    }
  }

  private static void ApplyPinState(PinView view, bool isSelected)
  {
    view.Frame.CancelAnimations();
    view.Labels.CancelAnimations();
    view.Frame.Scale = isSelected ? 1.08 : 1;
    view.Labels.Opacity = isSelected ? 1 : 0;
    view.Labels.TranslationY = isSelected ? 0 : 5;
    view.Labels.InputTransparent = !isSelected;
  }

  private void AnimatePin(PinView view, bool isSelected)
  {
    CozyMotion.Fire(async () =>
    {
      view.Frame.CancelAnimations();
      view.Labels.CancelAnimations();

      if (isSelected)
      {
        view.Labels.InputTransparent = false;
        view.Labels.Opacity = 0;
        view.Labels.TranslationY = 5;
        await Task.WhenAll(
          view.Frame.ScaleToAsync(1.08, 220, CozyMotion.Enter),
          view.Labels.FadeToAsync(1, 200, CozyMotion.Enter),
          view.Labels.TranslateToAsync(0, 0, 220, CozyMotion.Enter));
        return;
      }

      await Task.WhenAll(
        view.Frame.ScaleToAsync(1, 200, CozyMotion.Exit),
        view.Labels.FadeToAsync(0, 160, CozyMotion.Exit),
        view.Labels.TranslateToAsync(0, 5, 160, CozyMotion.Exit));
      view.Labels.InputTransparent = true;
    });
  }

  /// <summary>Projects the displayed radius onto the ring and repaints just the map canvas.</summary>
  private void UpdateCircleRadius()
  {
    if (_circleBaseRadius <= 0)
    {
      return;
    }

    var scale = Math.Clamp(_displayedRadiusKm / RadarDefaults.DefaultRadiusKm, 0.45, 1.6);
    _drawable.CircleRadius = (float)Math.Min(_circleBaseRadius * scale, _circleMaxRadius);
    _canvas.Invalidate();
  }

  private static double ToRadians(double degrees) => degrees * Math.PI / 180;

  private sealed record ProjectedPin(FallbackMapPin Pin, double East, double South);

  private sealed record PinView(View Row, Border Frame, VisualElement Labels);
}

/// <summary>Paints the stylized paper map, the dashed radius circle and the user dot.</summary>
internal sealed class RadarFallbackMapDrawable : IDrawable
{
  public PointF Center { get; set; }

  public float CircleRadius { get; set; }

  public float VisibleHeight { get; set; }

  public float Width { get; set; }

  public float Height { get; set; }

  public float RadiusKm { get; set; } = 5;

  public bool IsSampleLocation { get; set; } = true;

  public void Draw(ICanvas canvas, RectF dirtyRect)
  {
    if (Width <= 0 || Height <= 0)
    {
      return;
    }

    DrawBase(canvas);
    DrawBlocks(canvas);
    DrawStreets(canvas);

    if (IsSampleLocation)
    {
      DrawAreaLabel(canvas, "THONG LOR", 0.06f, 0.10f, HorizontalAlignment.Left);
      DrawAreaLabel(canvas, "EKKAMAI", 0.94f, 0.72f, HorizontalAlignment.Right);
    }

    DrawRadius(canvas);
    DrawUserDot(canvas);
    DrawCaption(canvas);
  }

  private void DrawBase(ICanvas canvas)
  {
    canvas.FillColor = Color.FromArgb("#F4F3F1");
    canvas.FillRectangle(0, 0, Width, Height);
  }

  private void DrawBlocks(ICanvas canvas)
  {
    canvas.FillColor = Color.FromArgb("#E4E7DF");
    canvas.FillRoundedRectangle(Width * 0.03f, Height * 0.04f, Width * 0.20f, Height * 0.13f, 7);
    canvas.FillRoundedRectangle(Width * 0.70f, Height * 0.30f, Width * 0.27f, Height * 0.20f, 12);
    canvas.FillRoundedRectangle(Width * 0.24f, Height * 0.52f, Width * 0.17f, Height * 0.09f, 8);
  }

  private void DrawStreets(ICanvas canvas)
  {
    canvas.StrokeLineCap = LineCap.Butt;

    canvas.StrokeColor = Colors.White;
    canvas.StrokeSize = 13;
    canvas.DrawLine(-Width * 0.05f, Height * 0.20f, Width * 1.05f, Height * 0.30f);
    canvas.DrawLine(-Width * 0.05f, Height * 0.52f, Width * 1.05f, Height * 0.64f);
    canvas.DrawLine(Width * 0.16f, -Height * 0.05f, Width * 0.34f, Height * 1.05f);
    canvas.DrawLine(Width * 0.62f, -Height * 0.05f, Width * 0.79f, Height * 1.05f);

    canvas.StrokeSize = 6;
    canvas.DrawLine(-Width * 0.05f, Height * 0.39f, Width * 1.05f, Height * 0.45f);
    canvas.DrawLine(Width * 0.40f, -Height * 0.05f, Width * 0.58f, Height * 1.05f);

    // The pale diagonal expressway of the mock.
    canvas.StrokeColor = Color.FromArgb("#D2CEC6");
    canvas.StrokeSize = 4;
    canvas.StrokeDashPattern = [5, 4];
    canvas.DrawLine(-Width * 0.05f, Height * 0.78f, Width * 1.05f, Height * 0.04f);
    canvas.StrokeDashPattern = Array.Empty<float>();

    canvas.StrokeColor = Color.FromArgb("#CBD4DB");
    canvas.StrokeSize = 16;
    canvas.DrawLine(-Width * 0.07f, Height * 0.82f, Width * 1.05f, Height * 0.07f);
  }

  private void DrawAreaLabel(ICanvas canvas, string text, float relativeX, float relativeY, HorizontalAlignment alignment)
  {
    canvas.FontColor = Color.FromArgb("#9B9B98");
    canvas.FontSize = 10;
    canvas.DrawString(text, Width * relativeX, VisibleHeight * relativeY, alignment);
  }

  private void DrawRadius(ICanvas canvas)
  {
    var radius = CircleRadius;

    canvas.FillColor = Colors.White.WithAlpha(0.12f);
    canvas.FillCircle(Center.X, Center.Y, radius);

    canvas.StrokeColor = Color.FromArgb("#90969A").WithAlpha(0.75f);
    canvas.StrokeSize = 1.4f;
    canvas.StrokeDashPattern = [6, 4];
    canvas.DrawCircle(Center.X, Center.Y, radius);
    canvas.StrokeDashPattern = Array.Empty<float>();
  }

  private void DrawUserDot(ICanvas canvas)
  {
    canvas.FillColor = Color.FromArgb("#171717").WithAlpha(0.06f);
    canvas.FillCircle(Center.X, Center.Y, 13);

    canvas.FillColor = Colors.White;
    canvas.FillCircle(Center.X, Center.Y, 10);

    canvas.FillColor = Color.FromArgb("#151515");
    canvas.FillCircle(Center.X, Center.Y, 6);
  }

  private void DrawCaption(ICanvas canvas)
  {
    var caption = IsSampleLocation ? "แผนที่จำลอง · ตำแหน่งตัวอย่าง" : "แผนที่จำลอง";
    canvas.FontColor = Color.FromArgb("#88888D");
    canvas.FontSize = 10.5f;
    canvas.DrawString(caption, 16, VisibleHeight - 18, HorizontalAlignment.Left);
  }
}
