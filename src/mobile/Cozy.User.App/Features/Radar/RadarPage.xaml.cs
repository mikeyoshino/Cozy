namespace Cozy.User.App.Features.Radar;

using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Map;
using Cozy.Mobile.Core.Radar;
using Cozy.Mobile.Shared;
using MPowerKit.GoogleMaps;
using MapCircle = MPowerKit.GoogleMaps.Circle;
using MapMarker = MPowerKit.GoogleMaps.Pin;

/// <summary>
/// Radar screen: renders the view model state on a native Google map (artist pins + radius circle)
/// and hosts the genre/radius filters, the event bottom sheet and the event detail overlay.
/// </summary>
/// <remarks>
/// All map work is deferred until the native map reports <c>NativeMapReady</c>: the view model attaches
/// itself from the constructor, long before the platform map view exists, so the current center, radius,
/// pins and selection are stored and replayed once the map is ready.
/// </remarks>
public partial class RadarPage : ContentPage, IMapSurface
{
  /// <summary>Extra room around the radius when fitting the camera, so pins do not sit on the edges.</summary>
  private const double CameraFitMargin = 1.25;

  private const double MetresPerKilometre = 1000;

  private const double RadiusCircleStrokeThickness = 2;

  private readonly RadarViewModel _viewModel;

  private readonly MapCircle _radiusCircle;

  private readonly Dictionary<Guid, MapMarker> _markers = new();

  private Point _center = new(RadarDefaults.Thonglor.Latitude, RadarDefaults.Thonglor.Longitude);

  private double _radiusKm = RadarDefaults.DefaultRadiusKm;

  private bool _isMapReady;

  private bool _isTrackingViewModel;

  private Guid? _selectedEventId;

  public RadarPage()
  {
    InitializeComponent();

    _viewModel = ServiceHelper.Get<RadarViewModel>();
    BindingContext = _viewModel;

    _radiusCircle = new MapCircle
    {
      Center = _center,
      Radius = _radiusKm * MetresPerKilometre,
      Stroke = new SolidColorBrush(Color.FromArgb("#90969A")),
      StrokeThickness = RadiusCircleStrokeThickness,
      StrokeDashArray = new DoubleCollection { 6, 4 },
      Fill = new SolidColorBrush(Colors.White.WithAlpha(0.04f)),
    };

    MapView.Circles = new List<MapCircle> { _radiusCircle };
    MapView.NativeMapReady += OnNativeMapReady;
    MapView.PinClick += OnPinClicked;

    _viewModel.AttachMap(this);
    UpdateListSummary();
  }

  public event EventHandler<Guid>? PinSelected;

  public void SetCenter(double latitude, double longitude)
  {
    _center = new Point(latitude, longitude);
    _radiusCircle.Center = _center;
    ApplyCameraIfReady();
  }

  public void SetRadius(double radiusKm)
  {
    _radiusKm = radiusKm;
    _radiusCircle.Radius = radiusKm * MetresPerKilometre;
    ApplyCameraIfReady();
  }

  public void SetPins(IReadOnlyList<MapPin> pins)
  {
    ArgumentNullException.ThrowIfNull(pins);

    var markers = new List<MapMarker>(pins.Count);
    _markers.Clear();

    foreach (var pin in pins)
    {
      var marker = new MapMarker
      {
        Position = new Point(pin.Latitude, pin.Longitude),
        Title = pin.Title,
        Snippet = pin.Subtitle,
        // The detail overlay is the radar's own detail surface; the native info window would duplicate it.
        ShowInfoWindowOnPinSelection = false,
        BindingContext = pin,
      };

      if (Uri.TryCreate(pin.ImageUrl, UriKind.Absolute, out var imageUri))
      {
        marker.Icon = ImageSource.FromUri(imageUri);
      }
      else
      {
        marker.DefaultIconColor = Color.FromArgb("#161616");
      }

      _markers[pin.EventId] = marker;
      markers.Add(marker);
    }

    MapView.Pins = markers;
  }

  public void SelectPin(Guid? eventId)
  {
    _selectedEventId = eventId;

    if (!_isMapReady)
    {
      return;
    }

    MapView.SelectedPin = eventId is { } id && _markers.TryGetValue(id, out var marker) ? marker : null;
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();

    if (!_isTrackingViewModel)
    {
      _viewModel.PropertyChanged += OnViewModelPropertyChanged;
      _viewModel.Events.CollectionChanged += OnEventsCollectionChanged;
      _isTrackingViewModel = true;
    }

    // Start the load first: OnAppearingAsync raises IsBusy before its first await, so the summary is
    // computed with a busy view model and the empty state does not flash on a cold start.
    var loading = _viewModel.OnAppearingAsync();
    UpdateListSummary();
    await loading;
  }

  protected override void OnDisappearing()
  {
    if (_isTrackingViewModel)
    {
      _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
      _viewModel.Events.CollectionChanged -= OnEventsCollectionChanged;
      _isTrackingViewModel = false;
    }

    base.OnDisappearing();
  }

  private void OnNativeMapReady()
  {
    _isMapReady = true;

    if (_selectedEventId is { } id && _markers.TryGetValue(id, out var marker))
    {
      MapView.SelectedPin = marker;
    }

    ApplyCameraIfReady();
  }

  private void OnPinClicked(MapMarker marker)
  {
    if (marker.BindingContext is MapPin pin)
    {
      PinSelected?.Invoke(this, pin.EventId);
    }
  }

  private async void OnRadiusChanged(object? sender, ValueChangedEventArgs e)
  {
    // The OneWay RadiusKm binding echoes the view model value back into the slider; only a value that
    // differs from the view model is a user drag and should reach the API (which also debounces).
    if (Math.Abs(e.NewValue - _viewModel.RadiusKm) < 0.001)
    {
      return;
    }

    await _viewModel.SetRadiusAsync(e.NewValue);
  }

  private async void OnGenreSelectionChanged(object? sender, SelectionChangedEventArgs e)
  {
    if (e.CurrentSelection.FirstOrDefault() is not GenreDto genre)
    {
      // Empty selection: raised when the "ทั้งหมด" button clears the chips, which handles the reset.
      return;
    }

    await _viewModel.SelectGenreAsync(genre);
  }

  private async void OnAllGenresClicked(object? sender, EventArgs e)
  {
    GenreChips.SelectedItem = null;
    await _viewModel.SelectGenreAsync(null);
  }

  private async void OnEventSelectionChanged(object? sender, SelectionChangedEventArgs e)
  {
    if (e.CurrentSelection.FirstOrDefault() is not RadarEvent radarEvent)
    {
      return;
    }

    await _viewModel.SelectEventAsync(radarEvent);

    // Let the same row open the detail again after it was closed; this raises another SelectionChanged
    // with an empty selection, which the guard above ignores.
    EventList.SelectedItem = null;
  }

  private async void OnCloseDetailClicked(object? sender, EventArgs e) =>
    await _viewModel.SelectEventAsync(null);

  private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateListSummary();

  private void OnEventsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateListSummary();

  private void UpdateListSummary()
  {
    EventCountLabel.Text = $"{_viewModel.Events.Count} งาน";
    EmptyStateView.IsVisible = _viewModel.Events.Count == 0 && !_viewModel.IsBusy && !_viewModel.HasError;
  }

  private void ApplyCameraIfReady()
  {
    if (!_isMapReady)
    {
      return;
    }

    MapView.MoveCamera(
      CameraUpdateFactory.FromCenterAndRadius(_center, _radiusKm * MetresPerKilometre * CameraFitMargin));
  }
}

/// <summary>Joins a venue's area onto its name for the "ร้าน · ย่าน" line.</summary>
public sealed class VenueSuffixConverter : IValueConverter
{
  public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    value is string area && !string.IsNullOrWhiteSpace(area) ? $" · {area}" : string.Empty;

  public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    throw new NotSupportedException();
}

/// <summary>True when the bound value is set; drives the detail overlay's visibility.</summary>
public sealed class NotNullConverter : IValueConverter
{
  public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not null;

  public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    throw new NotSupportedException();
}

/// <summary>Formats a nullable starting price as a baht amount, or "เข้าฟรี" when there is none.</summary>
public sealed class PriceTextConverter : IValueConverter
{
  public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    value is decimal price ? $"฿{price:0}" : "เข้าฟรี";

  public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    throw new NotSupportedException();
}

/// <summary>Describes whether the radar is centred on the device or on the Thonglor sample point.</summary>
public sealed class LocationTextConverter : IValueConverter
{
  public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    value is true ? "ตำแหน่งตัวอย่าง · ทองหล่อ" : "ตำแหน่งของคุณ";

  public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    throw new NotSupportedException();
}
