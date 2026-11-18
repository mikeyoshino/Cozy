namespace Cozy.User.App.Features.Radar;

using System.Collections.ObjectModel;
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
/// when a Maps API key is configured, and on the designed <see cref="FallbackMapView"/> when it is not.
/// Hosts the radius input, genre chips, the event bottom sheet and the event detail sheet.
/// </summary>
/// <remarks>
/// The page is still the view model's <see cref="IMapSurface"/>: every map operation is applied to the
/// native map and mirrored to the fallback layer, and a pin tap on either surface raises
/// <see cref="PinSelected"/> so the view model's selection pipeline is shared.
/// </remarks>
public partial class RadarPage : ContentPage, IMapSurface
{
  /// <summary>Extra room around the radius when fitting the camera, so pins do not sit on the edges.</summary>
  private const double CameraFitMargin = 1.25;

  private const double MetresPerKilometre = 1000;

  private const double RadiusCircleStrokeThickness = 2;

  /// <summary>How long to wait for the native map before showing the designed layer instead.</summary>
  private const int NativeMapFallbackDelayMilliseconds = 4000;

  /// <summary>Share of the map area the event sheet covers; roughly 42% of the page in the mock.</summary>
  private const double SheetShareOfMapArea = 0.526;

  /// <summary>Handle (13) + "??????????????????" row (44) inside the event sheet.</summary>
  private const double SheetHeaderHeight = 57;

  private readonly RadarViewModel _viewModel;

  private readonly MapCircle _radiusCircle;

  private readonly Dictionary<Guid, MapMarker> _markers = new();

  private readonly ObservableCollection<RadarEventRow> _rows = [];

  private readonly bool _hasMapApiKey = MapApiKey.IsConfigured();

  private Point _center = new(RadarDefaults.Thonglor.Latitude, RadarDefaults.Thonglor.Longitude);

  private double _radiusKm = RadarDefaults.DefaultRadiusKm;

  private bool _isMapReady;

  private bool _isTrackingViewModel;

  private bool _isSyncingSlider;

  private Guid? _selectedEventId;

  public RadarPage()
  {
    InitializeComponent();

    _viewModel = ServiceHelper.Get<RadarViewModel>();
    BindingContext = _viewModel;

    EventList.ItemsSource = _rows;

    RadiusSlider.Minimum = RadarDefaults.MinRadiusKm;
    RadiusSlider.Maximum = RadarDefaults.MaxRadiusKm;
    RadiusSlider.Value = _viewModel.RadiusKm;
    RadiusSlider.ValueChanged += OnRadiusSliderValueChanged;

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

    FallbackMap.PinTapped += OnFallbackPinTapped;
    FallbackMap.SetCenter(_center.X, _center.Y);
    FallbackMap.SetRadius(_radiusKm);
    FallbackMap.SetSampleLocation(_viewModel.IsSampleLocation);

    if (_hasMapApiKey)
    {
      // A real key is configured: keep the native map and only fall back if it is slower than the delay.
      FallbackMap.IsVisible = false;
      _ = ShowFallbackWhenMapIsSlowAsync();
    }
    else
    {
      // No key: the native map would be an empty beige box, so show the designed layer right away.
      MapView.IsVisible = false;
      FallbackMap.IsVisible = true;
    }

    _viewModel.AttachMap(this);
    UpdateListSummary();

    MapArea.SizeChanged += OnMapAreaSizeChanged;
  }

  private void OnMapAreaSizeChanged(object? sender, EventArgs e)
  {
    var height = MapArea.Height;

    if (height <= 0)
    {
      return;
    }

    var sheetHeight = Math.Round(height * SheetShareOfMapArea);
    var mapHeight = height - sheetHeight;

    if (Math.Abs(MapArea.RowDefinitions[0].Height.Value - mapHeight) < 0.5)
    {
      return;
    }

    MapArea.RowDefinitions[0].Height = new GridLength(mapHeight, GridUnitType.Absolute);
    MapArea.RowDefinitions[1].Height = new GridLength(sheetHeight, GridUnitType.Absolute);

    // The sheet is a fixed-height slice: the list must be told its exact height or the border would
    // measure it unconstrained and draw the extra rows over the page below the sheet.
    EventList.HeightRequest = Math.Max(96, sheetHeight - SheetHeaderHeight);
  }

  public event EventHandler<Guid>? PinSelected;

  public void SetCenter(double latitude, double longitude)
  {
    _center = new Point(latitude, longitude);
    _radiusCircle.Center = _center;
    FallbackMap.SetCenter(latitude, longitude);
    ApplyCameraIfReady();
  }

  public void SetRadius(double radiusKm)
  {
    _radiusKm = radiusKm;
    _radiusCircle.Radius = radiusKm * MetresPerKilometre;
    FallbackMap.SetRadius(radiusKm);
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

    RebuildDisplayState();
  }

  public void SelectPin(Guid? eventId)
  {
    _selectedEventId = eventId;
    FallbackMap.SetSelected(eventId);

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
      _viewModel.Genres.CollectionChanged += OnGenresCollectionChanged;
      _isTrackingViewModel = true;
    }

    // Start the load first: OnAppearingAsync raises IsBusy before its first await, so the summary is
    // computed with a busy view model and the empty state does not flash on a cold start.
    var loading = _viewModel.OnAppearingAsync();
    UpdateListSummary();
    SyncDetailChrome();
    await loading;

    RefreshChipStyles();
  }

  protected override void OnDisappearing()
  {
    if (_isTrackingViewModel)
    {
      _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
      _viewModel.Events.CollectionChanged -= OnEventsCollectionChanged;
      _viewModel.Genres.CollectionChanged -= OnGenresCollectionChanged;
      _isTrackingViewModel = false;
    }

    base.OnDisappearing();
  }

  private void OnNativeMapReady()
  {
    if (!_hasMapApiKey)
    {
      // The blank native map is deliberately hidden; keep the designed layer in charge of the visuals.
      return;
    }

    _isMapReady = true;
    MapView.IsVisible = true;
    FallbackMap.IsVisible = false;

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

  private void OnFallbackPinTapped(object? sender, Guid eventId) => PinSelected?.Invoke(this, eventId);

  private async Task ShowFallbackWhenMapIsSlowAsync()
  {
    await Task.Delay(NativeMapFallbackDelayMilliseconds);

    if (!_isMapReady)
    {
      MapView.IsVisible = false;
      FallbackMap.IsVisible = true;
    }
  }

  private void OnLocateClicked(object? sender, EventArgs e) => _viewModel.LocateCommand.Execute(null);

  private async void OnRadiusSliderValueChanged(object? sender, double value)
  {
    if (_isSyncingSlider || Math.Abs(value - _viewModel.RadiusKm) < 0.001)
    {
      return;
    }

    await _viewModel.SetRadiusAsync(value);
  }

  private async void OnGenreChipClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: GenreDto genre })
    {
      await _viewModel.SelectGenreAsync(genre);
    }
  }

  private async void OnAllGenresClicked(object? sender, EventArgs e) => await _viewModel.SelectGenreAsync(null);

  private void OnFilterClicked(object? sender, EventArgs e) =>
    GenreChipsScroll.IsVisible = !GenreChipsScroll.IsVisible;

  private async void OnEventSelectionChanged(object? sender, SelectionChangedEventArgs e)
  {
    if (e.CurrentSelection.FirstOrDefault() is not RadarEventRow row)
    {
      return;
    }

    await _viewModel.SelectEventAsync(row.Event);

    // Let the same row open the detail again after it was closed; this raises another SelectionChanged
    // with an empty selection, which the guard above ignores.
    EventList.SelectedItem = null;
  }

  private async void OnCloseDetailClicked(object? sender, EventArgs e) => await _viewModel.SelectEventAsync(null);

  private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    switch (e.PropertyName)
    {
      case nameof(RadarViewModel.RadiusKm):
        SyncSliderValue();
        break;
      case nameof(RadarViewModel.IsSampleLocation):
        FallbackMap.SetSampleLocation(_viewModel.IsSampleLocation);
        break;
      case nameof(RadarViewModel.SelectedEvent):
        FallbackMap.SetSelected(_viewModel.SelectedEvent?.Id);
        SyncDetailChrome();
        break;
      case nameof(RadarViewModel.SelectedGenre):
        RefreshChipStyles();
        break;
    }

    UpdateListSummary();
  }

  private void OnEventsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateListSummary();

  private void OnGenresCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshChipStyles();

  private void UpdateListSummary() => EventCountLabel.Text = $"{_viewModel.Events.Count} งาน";

  /// <summary>
  /// The detail sheet is a full-screen modal in the mock, so the Shell tab bar is hidden while it is
  /// open and restored when it closes.
  /// </summary>
  private void SyncDetailChrome() =>
    Shell.SetTabBarIsVisible(this, _viewModel.SelectedEvent is null);

  /// <summary>Rebuilds the sheet rows and the fallback photo pins from the current radar results.</summary>
  private void RebuildDisplayState()
  {
    _rows.Clear();

    foreach (var radarEvent in _viewModel.Events)
    {
      _rows.Add(new RadarEventRow(radarEvent, ResolveGenreName(radarEvent)));
    }

    FallbackMap.SetPins(_viewModel.Events
      .Select(radarEvent => new FallbackMapPin(
        radarEvent.Id,
        radarEvent.ArtistName,
        radarEvent.VenueName,
        FormatPinMeta(radarEvent),
        radarEvent.ArtistImageUrl,
        radarEvent.Latitude,
        radarEvent.Longitude))
      .ToArray());

    FallbackMap.SetSelected(_viewModel.SelectedEvent?.Id);
    UpdateListSummary();
  }

  private string? ResolveGenreName(RadarEvent radarEvent) =>
    radarEvent.GenreIds
      .Select(genreId => _viewModel.Genres.FirstOrDefault(genre => genre.Id == genreId)?.Name)
      .FirstOrDefault(name => name is not null);

  private static string FormatPinMeta(RadarEvent radarEvent) =>
    $"{radarEvent.StartsAt.ToString("HH:mm", CultureInfo.InvariantCulture)} · "
    + (radarEvent.PriceFrom is decimal price ? $"฿{price:0}" : "เข้าฟรี");

  private void SyncSliderValue()
  {
    if (Math.Abs(RadiusSlider.Value - _viewModel.RadiusKm) < 0.001)
    {
      return;
    }

    _isSyncingSlider = true;

    try
    {
      RadiusSlider.Value = _viewModel.RadiusKm;
    }
    finally
    {
      _isSyncingSlider = false;
    }
  }

  private void RefreshChipStyles()
  {
    var selected = _viewModel.SelectedGenre;
    ApplyChipStyle(AllGenresChip, selected is null);

    foreach (var child in GenreChipLayout.Children)
    {
      if (child is Button button && button.BindingContext is GenreDto genre)
      {
        ApplyChipStyle(button, selected is not null && genre.Id == selected.Id);
      }
    }
  }

  private static void ApplyChipStyle(Button button, bool isSelected)
  {
    var key = isSelected ? "ChipButtonSelected" : "ChipButton";

    if (Application.Current?.Resources.TryGetValue(key, out var style) == true && style is Style chipStyle)
    {
      button.Style = chipStyle;
    }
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

/// <summary>One bottom-sheet row: a radar event with the display strings the mock's row needs.</summary>
public sealed class RadarEventRow
{
  private readonly string? _genreName;

  public RadarEventRow(RadarEvent radarEvent, string? genreName)
  {
    Event = radarEvent;
    _genreName = genreName;
  }

  public RadarEvent Event { get; }

  public string ArtistName => Event.ArtistName;

  public string? ArtistImageUrl => Event.ArtistImageUrl;

  public string VenueLine => string.IsNullOrWhiteSpace(Event.VenueArea)
    ? Event.VenueName
    : $"{Event.VenueName} · {Event.VenueArea}";

  /// <summary>"21:00 น." — the sheet row's third line; the genre follows in secondary ink.</summary>
  public string TimeText => $"{Event.StartsAt.ToString("HH:mm", CultureInfo.InvariantCulture)} น.";

  public string GenreText => string.IsNullOrWhiteSpace(_genreName) ? string.Empty : $" · {_genreName}";

  public string PriceText => Event.PriceFrom is decimal price ? $"฿{price:0}" : "เข้าฟรี";

  public string DistanceText => $"{Event.DistanceKm:0.0} กม.";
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

/// <summary>True when a bound list has at least one item; hides the empty "ตารางร้าน" block.</summary>
public sealed class NotEmptyConverter : IValueConverter
{
  public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    value is System.Collections.IEnumerable items && items.Cast<object>().Any();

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
    value is true ? "ทองหล่อ, กรุงเทพฯ" : "ตำแหน่งของคุณ";

  public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    throw new NotSupportedException();
}

/// <summary>
/// The detail sheet's date line, always in Thai: "พ. 18 พ.ย. · 20:00 น." — the app may run on a device
/// whose culture is not Thai, so the format is forced rather than following the current culture.
/// </summary>
public sealed class ThaiScheduleTextConverter : IValueConverter
{
  private static readonly CultureInfo ThaiCulture = CultureInfo.GetCultureInfo("th-TH");

  public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    value is DateTime startsAt ? startsAt.ToString("ddd d MMM", ThaiCulture) + $" · {startsAt.Hour:00}:{startsAt.Minute:00} น." : string.Empty;

  public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
    throw new NotSupportedException();
}
