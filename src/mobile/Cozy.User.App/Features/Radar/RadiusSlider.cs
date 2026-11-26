namespace Cozy.User.App.Features.Radar;

using Cozy.Mobile.Core.Location;

/// <summary>
/// The mock's radius input: a 3px keyline track with a small white ring thumb.
/// </summary>
/// <remarks>
/// The platform <see cref="Slider"/> is a Material seek bar with a thick track, a large thumb and
/// horizontal insets, which is nowhere near the mock. This control draws the same value model on a
/// <see cref="GraphicsView"/> and reports <see cref="ValueChanged"/> while the thumb travels; the radar
/// view model already debounces, so the search still fires once for the settled radius.
/// </remarks>
public sealed class RadiusSlider : ContentView
{
  private const double TrackThickness = 3;
  private const double ThumbDiameter = 18;
  private const double ThumbBorder = 1;
  private const double SideInset = ThumbDiameter / 2;

  private readonly RadiusSliderDrawable _drawable = new();

  private double _minimum = 1;
  private double _maximum = RadarDefaults.MaxRadiusKm;
  private double _value = 5;
  private double _step;
  private double _dragStartValue;

  public RadiusSlider()
  {
    HeightRequest = 28;

    var canvas = new GraphicsView { Drawable = _drawable };
    Content = canvas;

    var pan = new PanGestureRecognizer();
    pan.PanUpdated += OnPanUpdated;
    canvas.GestureRecognizers.Add(pan);

    // Tapping the track jumps the thumb there; dragging keeps the continuous gesture.
    var tap = new TapGestureRecognizer();
    tap.Tapped += OnTapped;
    canvas.GestureRecognizers.Add(tap);

    RefreshDrawable();
  }

  public event EventHandler<double>? ValueChanged;

  public double Minimum
  {
    get => _minimum;
    set
    {
      _minimum = value;
      Value = Math.Clamp(_value, _minimum, _maximum);
    }
  }

  public double Maximum
  {
    get => _maximum;
    set
    {
      _maximum = value;
      Value = Math.Clamp(_value, _minimum, _maximum);
    }
  }

  /// <summary>
  /// Optional snapping increment, e.g. 0.5 for the radius modal. Zero keeps the slider continuous.
  /// </summary>
  public double Step
  {
    get => _step;
    set => _step = Math.Max(0, value);
  }

  public double Value
  {
    get => _value;
    set
    {
      var clamped = Math.Clamp(Snap(value), _minimum, _maximum);

      if (Math.Abs(clamped - _value) < 0.0005)
      {
        return;
      }

      _value = clamped;
      RefreshDrawable();
      ValueChanged?.Invoke(this, _value);
    }
  }

  protected override void OnSizeAllocated(double width, double height)
  {
    base.OnSizeAllocated(width, height);
    RefreshDrawable();
  }

  private void OnPanUpdated(object? sender, PanUpdatedEventArgs e)
  {
    switch (e.StatusType)
    {
      case GestureStatus.Started:
        _dragStartValue = _value;
        break;

      case GestureStatus.Running:
        var travel = Width - (SideInset * 2);

        if (travel > 0 && _maximum > _minimum)
        {
          Value = _dragStartValue + (e.TotalX / travel * (_maximum - _minimum));
        }

        break;

      default:
        break;
    }
  }

  private void OnTapped(object? sender, TappedEventArgs e)
  {
    if (sender is not GraphicsView canvas || e.GetPosition(canvas) is not { } point)
    {
      return;
    }

    var travel = Width - (SideInset * 2);

    if (travel <= 0 || _maximum <= _minimum)
    {
      return;
    }

    var fraction = Math.Clamp((point.X - SideInset) / travel, 0, 1);
    Value = _minimum + (fraction * (_maximum - _minimum));
  }

  private double Snap(double value) =>
    _step <= 0 ? value : Math.Round(value / _step, MidpointRounding.AwayFromZero) * _step;

  private void RefreshDrawable()
  {
    _drawable.Minimum = _minimum;
    _drawable.Maximum = _maximum;
    _drawable.Value = _value;
    _drawable.Width = (float)Math.Max(0, Width);
    _drawable.Height = (float)Math.Max(0, HeightRequest);
    _drawable.SideInset = (float)SideInset;
    _drawable.TrackThickness = (float)TrackThickness;
    _drawable.ThumbDiameter = (float)ThumbDiameter;
    _drawable.ThumbBorder = (float)ThumbBorder;

    (Content as GraphicsView)?.Invalidate();
  }
}

/// <summary>Paints the keyline track and the white thumb of <see cref="RadiusSlider"/>.</summary>
internal sealed class RadiusSliderDrawable : IDrawable
{
  public double Minimum { get; set; } = 1;

  public double Maximum { get; set; } = RadarDefaults.MaxRadiusKm;

  public double Value { get; set; } = 5;

  public float Width { get; set; }

  public float Height { get; set; } = 28;

  public float SideInset { get; set; }

  public float TrackThickness { get; set; }

  public float ThumbDiameter { get; set; }

  public float ThumbBorder { get; set; }

  public void Draw(ICanvas canvas, RectF dirtyRect)
  {
    if (Width <= 0 || Maximum <= Minimum)
    {
      return;
    }

    var midY = Height / 2;
    var trackLeft = SideInset;
    var trackRight = Width - SideInset;
    var fraction = (float)Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0, 1);
    var thumbX = trackLeft + ((trackRight - trackLeft) * fraction);

    canvas.StrokeSize = TrackThickness;
    canvas.StrokeColor = Color.FromArgb("#D9D9DE");
    canvas.StrokeLineCap = LineCap.Round;
    canvas.DrawLine(trackLeft, midY, trackRight, midY);

    // White ring thumb with a hairline border and a faint drop shadow, like the mock's slider.
    canvas.FillColor = Colors.Black.WithAlpha(0.05f);
    canvas.FillCircle(thumbX, midY + 1, (ThumbDiameter / 2) + 1);

    canvas.FillColor = Colors.White;
    canvas.FillCircle(thumbX, midY, ThumbDiameter / 2);

    canvas.StrokeSize = ThumbBorder;
    canvas.StrokeColor = Color.FromArgb("#D0D0D5");
    canvas.DrawCircle(thumbX, midY, ThumbDiameter / 2);
  }
}
