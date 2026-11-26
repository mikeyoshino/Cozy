namespace Cozy.User.App.Features.Radar;

using System.Globalization;
using Cozy.Mobile.Core.Map;
using Microsoft.Maui.Controls.Shapes;

/// <summary>Shared touch targets and artist lights for the geographic and keyless maps.</summary>
internal sealed class RadarMarkerLayer : AbsoluteLayout
{
  public const double StoreSize = 60;
  public const double ArtistSize = 60;
  public const double GroupSpacing = ArtistSize + 3;
  private readonly List<(Border Ring, bool Live)> _lights = [];
  private readonly IDispatcherTimer _timer;
  private readonly Border _userDot = new()
  {
    InputTransparent = true,
    Stroke = Colors.White,
    StrokeThickness = 2,
    StrokeShape = new RoundRectangle { CornerRadius = 8 },
    BackgroundColor = Color.FromArgb("#FF3834"),
    ZIndex = 1,
  };
  private bool _active;

  public RadarMarkerLayer()
  {
    InputTransparent = true;
    CascadeInputTransparent = false;
    _timer = Dispatcher.CreateTimer();
    _timer.IsRepeating = true;
    _timer.Interval = TimeSpan.FromMilliseconds(90);
    _timer.Tick += (_, _) => Pulse();
    Loaded += (_, _) => UpdateTimer();
    Unloaded += (_, _) => _timer.Stop();
  }

  public event EventHandler<RadarPinGroup>? GroupTapped;

  public void SetActive(bool active)
  {
    _active = active;
    UpdateTimer();
  }

  public void ClearMarkers()
  {
    _timer.Stop();
    _lights.Clear();
    Children.Clear();
  }

  public static double Size(RadarPinGroup group) => group.Representative.HasArtist ? ArtistSize : StoreSize;

  public void ShowFocusedVenue(MapPin pin, double x, double y)
  {
    var group = new RadarPinGroup(x, y, [pin]);
    AddMarker(group, x, y, pin.VenueId);
  }

  public void ShowUserLocation(double x, double y)
  {
    const double diameter = 13;
    AbsoluteLayout.SetLayoutBounds(_userDot, new Rect(x - diameter / 2, y - diameter / 2, diameter, diameter));
    Children.Add(_userDot);
  }

  public void AddMarker(RadarPinGroup group, double x, double y, Guid? selected)
  {
    var pin = group.Representative;
    var size = Size(group);
    var outer = new Grid();
    var isSelected = group.Pins.Any(p => p.VenueId == selected);
    var content = new Grid();
    var label = new Label
    {
      FontFamily = "MaterialIcons",
      FontSize = pin.HasArtist ? 28 : 18,
      TextColor = Colors.White,
      HorizontalTextAlignment = TextAlignment.Center,
      VerticalTextAlignment = TextAlignment.Center,
    };
    content.Children.Add(label);
    if (pin.HasArtist)
    {
      label.SetDynamicResource(Label.TextProperty, "IconMic");
      if (Uri.TryCreate(pin.ImageUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
      {
        content.Children.Add(new Image { Source = ImageSource.FromUri(uri), Aspect = Aspect.AspectFill });
      }
    }
    else if (group.Pins.Count == 1)
    {
      label.SetDynamicResource(Label.TextProperty, "IconStorefront");
    }
    else
    {
      label.FontFamily = "GoogleSansBold";
      label.FontSize = 13;
      label.Text = group.Pins.Count.ToString(CultureInfo.CurrentCulture);
    }

    var border = new Border
    {
      Margin = pin.HasArtist ? 2 : 0,
      BackgroundColor = Color.FromArgb("#252529"),
      Stroke = isSelected ? Color.FromArgb("#FF3834") : Color.FromArgb("#777777"),
      StrokeThickness = isSelected ? 3 : 1.5,
      StrokeShape = new RoundRectangle { CornerRadius = size / 2 },
      Content = content,
      InputTransparent = true,
    };
    outer.Children.Add(border);
    if (isSelected)
    {
      var ring = new Border
      {
        BackgroundColor = Colors.Transparent,
        StrokeShape = new RoundRectangle { CornerRadius = size / 2 },
        StrokeThickness = pin.IsPerforming ? 2.5 : 1.75,
        Stroke = new LinearGradientBrush(new GradientStopCollection
        {
          new(Color.FromArgb("#ff3834"), 0), new(Color.FromArgb("#ff3834"), 0.52f),
          new(Color.FromArgb("#ff8787"), 1),
        }, new Point(0, 0), new Point(1, 1)),
        InputTransparent = true,
      };
      outer.Children.Add(ring);
      _lights.Add((ring, pin.IsPerforming));
      UpdateTimer();
    }

    if (pin.HasArtist && group.Pins.Count > 1)
    {
      outer.Children.Add(new Border
      {
        Stroke = Colors.White,
        StrokeThickness = 1,
        BackgroundColor = Color.FromArgb("#322421"),
        StrokeShape = new RoundRectangle { CornerRadius = 8 },
        Padding = new Thickness(3, 0),
        MinimumWidthRequest = 14,
        HorizontalOptions = LayoutOptions.End,
        VerticalOptions = LayoutOptions.End,
        InputTransparent = true,
        Content = new Label
        {
          Text = group.Pins.Count.ToString(CultureInfo.CurrentCulture),
          FontSize = 9,
          TextColor = Colors.White,
          FontFamily = "GoogleSansBold",
          HorizontalTextAlignment = TextAlignment.Center
        },
      });
    }

    SemanticProperties.SetDescription(outer, string.Join(", ", group.Pins.Select(p => p.HasArtist ? $"{p.Title} · {p.Subtitle}" : p.Title)));
    var tap = new TapGestureRecognizer();
    tap.Tapped += (_, _) => GroupTapped?.Invoke(this, group);
    outer.GestureRecognizers.Add(tap);
    AbsoluteLayout.SetLayoutBounds(outer, new Rect(x - size / 2, y - size / 2, size, size));
    Children.Add(outer);
  }

  private void UpdateTimer()
  {
    if (!_active || !IsLoaded || _lights.Count == 0)
    {
      _timer.Stop();
    }
    else if (!_timer.IsRunning)
    {
      Pulse();
      _timer.Start();
    }
  }

  private void Pulse()
  {
    var wave = (1 + Math.Sin(Environment.TickCount64 * (2 * Math.PI / 1900))) / 2;
    foreach (var (ring, live) in _lights)
    {
      ring.Opacity = live ? 0.66 + 0.33 * wave : 0.35 + 0.24 * wave;
      ring.Scale = 0.96 + (live ? 0.07 : 0.045) * wave;
    }
  }
}
