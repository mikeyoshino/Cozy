namespace Cozy.User.App.Features.Radar;

using Cozy.Mobile.Core.Location;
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
/// white-bordered photo pins with the mock's three-line labels.
/// <para>
/// Pin placement comes from a local projection of each venue around the radar centre
/// (<c>east = Δlng · kmPerDegLng</c>, <c>south = Δlat · 111</c>): the east/west offset picks the pin's
/// column and the north/south offset orders it down that column, so a venue east of the centre still sits
/// on the right and a northern venue sits above a southern one. A literal projection cannot be used
/// verbatim at 1:1 scale: every seeded Thonglor venue is within 1.3 km of the centre while the default
/// radius is 5 km, so all six pins would stack into one illegible clump. The columns are a legibility
/// arrangement on top of the projection, which is honest for a layer that labels itself <c>แผนที่จำลอง</c>.
/// </para>
/// </remarks>
public sealed class FallbackMapView : ContentView
{
  private const double PinSize = 56;

  private const double PinLabelWidth = 92;

  private const double PinLabelGap = 7;

  /// <summary>Share of the map row covered by the event sheet; pins are laid out above it.</summary>
  private const double SheetRatio = 0.526;

  private const double EdgePadding = 10;

  private readonly GraphicsView _canvas;

  private readonly AbsoluteLayout _pinLayer;

  private readonly RadarFallbackMapDrawable _drawable = new();

  private readonly Dictionary<Guid, Border> _pinFrames = new();

  private IReadOnlyList<FallbackMapPin> _pins = [];

  private double _centerLatitude = RadarDefaults.Thonglor.Latitude;

  private double _centerLongitude = RadarDefaults.Thonglor.Longitude;

  private double _radiusKm = RadarDefaults.DefaultRadiusKm;

  private double _laidOutWidth = -1;

  private double _laidOutHeight = -1;

  private Guid? _selectedEventId;

  private bool _isSampleLocation = true;

  public FallbackMapView()
  {
    _pinLayer = new AbsoluteLayout();
    _canvas = new GraphicsView { Drawable = _drawable };
    Content = new Grid { Children = { _canvas, _pinLayer } };
  }

  public event EventHandler<Guid>? PinTapped;

  /// <summary>Shares the centre the radar view model is searching around.</summary>
  public void SetCenter(double latitude, double longitude)
  {
    _centerLatitude = latitude;
    _centerLongitude = longitude;
    LayoutPins();
  }

  /// <summary>Shares the search radius so the dashed circle scales with it.</summary>
  public void SetRadius(double radiusKm)
  {
    _radiusKm = radiusKm;
    LayoutPins();
  }

  /// <summary>Tells the layer whether the radar centre is the real device position or the sample point.</summary>
  public void SetSampleLocation(bool isSampleLocation)
  {
    _isSampleLocation = isSampleLocation;
    LayoutPins();
  }

  /// <summary>Rebuilds the photo pins from the current radar results.</summary>
  public void SetPins(IReadOnlyList<FallbackMapPin> pins)
  {
    ArgumentNullException.ThrowIfNull(pins);

    _pins = pins;
    LayoutPins();
  }

  /// <summary>Highlights the pin that owns the open detail sheet.</summary>
  public void SetSelected(Guid? eventId)
  {
    if (_selectedEventId == eventId)
    {
      return;
    }

    _selectedEventId = eventId;
    ApplySelection();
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
    LayoutPins();
  }

  private void LayoutPins()
  {
    if (_laidOutWidth <= 0 || _laidOutHeight <= 0)
    {
      return;
    }

    var visibleHeight = Math.Max(160, _laidOutHeight * (1 - SheetRatio));
    var centerX = (float)(_laidOutWidth / 2);
    var centerY = (float)(visibleHeight / 2);
    var circleRadius = (float)Math.Min(_laidOutWidth * 0.35, visibleHeight * 0.42);

    _drawable.Center = new PointF(centerX, centerY);
    _drawable.CircleRadius = circleRadius;
    _drawable.VisibleHeight = (float)visibleHeight;
    _drawable.Width = (float)_laidOutWidth;
    _drawable.Height = (float)_laidOutHeight;
    _drawable.IsSampleLocation = _isSampleLocation;
    _drawable.RadiusKm = (float)_radiusKm;
    _canvas.Invalidate();

    _pinLayer.Children.Clear();
    _pinFrames.Clear();

    if (_pins.Count == 0)
    {
      return;
    }

    var projected = ProjectPins();

    // Split the results into two balanced columns, west of the centre first, then order each column from
    // north to south. Balancing keeps every pin legible even when all venues sit on the same side of the
    // centre; the projection order still decides which pin ends up where.
    var ordered = projected.OrderBy(pin => pin.East).ToList();
    var westCount = (ordered.Count + 1) / 2;
    var westColumn = ordered.Take(westCount).OrderBy(pin => pin.South).ToList();
    var eastColumn = ordered.Skip(westCount).OrderBy(pin => pin.South).ToList();

    PlaceColumn(westColumn, (float)(_laidOutWidth * 0.185), labelLeft: false, (float)visibleHeight);
    PlaceColumn(eastColumn, (float)(_laidOutWidth * 0.815), labelLeft: true, (float)visibleHeight);

    ApplySelection();
  }

  /// <summary>
  /// Lays one column's pins from north to south between the clock edge and the sheet. Four rows is the
  /// natural maximum here; a filtered result with more is squeezed by the fixed column bounds.
  /// </summary>
  private void PlaceColumn(
    IReadOnlyList<ProjectedPin> pins,
    float columnX,
    bool labelLeft,
    float visibleHeight)
  {
    if (pins.Count == 0)
    {
      return;
    }

    var top = (float)((PinSize / 2) + EdgePadding);
    // Keep the drawn "???????????" caption clear of the lowest pin.
    var bottom = visibleHeight - (float)((PinSize / 2) + EdgePadding + 26);

    for (var index = 0; index < pins.Count; index++)
    {
      var y = pins.Count <= 1
        ? (top + bottom) / 2
        : top + ((bottom - top) * index / (pins.Count - 1));

      var x = columnX + ((index % 2 == 0) ? 4 : -4);

      _pinLayer.Children.Add(BuildPinRow(pins[index].Pin, x, y, labelLeft));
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

    _pinFrames[pin.EventId] = frame;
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
    tap.Tapped += (_, _) => PinTapped?.Invoke(this, pin.EventId);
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
      Children =
      {
        new Label
        {
          Text = pin.ArtistName,
          FontSize = 10,
          FontAttributes = FontAttributes.Bold,
          TextColor = Color.FromArgb("#161616"),
          MaxLines = 1,
          LineBreakMode = LineBreakMode.TailTruncation,
          HorizontalTextAlignment = alignment,
        },
        new Label
        {
          Text = pin.VenueName,
          FontSize = 9,
          TextColor = Color.FromArgb("#4A4C52"),
          MaxLines = 1,
          LineBreakMode = LineBreakMode.TailTruncation,
          HorizontalTextAlignment = alignment,
        },
        new Label
        {
          Text = pin.MetaText,
          FontSize = 8.5,
          TextColor = Color.FromArgb("#72767C"),
          MaxLines = 1,
          LineBreakMode = LineBreakMode.TailTruncation,
          HorizontalTextAlignment = alignment,
        },
      },
    };

    var tap = new TapGestureRecognizer();
    tap.Tapped += (_, _) => PinTapped?.Invoke(this, pin.EventId);
    labels.GestureRecognizers.Add(tap);

    return labels;
  }

  private void ApplySelection()
  {
    foreach (var (eventId, frame) in _pinFrames)
    {
      var isSelected = eventId == _selectedEventId;
      frame.Stroke = isSelected ? Color.FromArgb("#8E939A") : Colors.White;
    }
  }

  private static double ToRadians(double degrees) => degrees * Math.PI / 180;

  private sealed record ProjectedPin(FallbackMapPin Pin, double East, double South);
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
    canvas.DrawString(caption, 16, VisibleHeight - 26, HorizontalAlignment.Left);
  }
}
