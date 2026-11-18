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
using Cozy.User.App.Animations;
using MPowerKit.GoogleMaps;
using MapCircle = MPowerKit.GoogleMaps.Circle;
using MapMarker = MPowerKit.GoogleMaps.Pin;

/// <summary>
/// Radar screen: a full-page map (native Google map when a Maps API key is configured, the designed
/// <see cref="FallbackMapView"/> otherwise) with floating chrome. The radius input lives in a modal and the
/// event sheet appears only after the user picks a place.
/// </summary>
/// <remarks>
/// State model:
/// <list type="bullet">
/// <item><c>MapOnly</c> — full-bleed map, title/location capsule, radius + locate round buttons, event-count
/// pill; no radius slider and no sheet.</item>
/// <item><c>RadiusModal</c> — scrim + rounded panel (radius slider, genre chips, แสดงผล). Radius/genre are
/// staged locally and applied once when the panel is confirmed.</item>
/// <item><c>SelectionSheet.List</c> — the pill opens the event list; rows switch the same sheet to detail.</item>
/// <item><c>SelectionSheet.Detail</c> — a pin (or row) slides the sheet up with the event; tapping another
/// pin keeps the sheet up and cross-fades its content.</item>
/// </list>
/// Every transition runs through <see cref="CozyMotion"/>; each animated sequence carries a version token so
/// taps during an in-flight animation supersede it safely.
/// </remarks>
public partial class RadarPage : ContentPage, IMapSurface
{
  /// <summary>Extra room around the radius when fitting the camera, so pins do not sit on the edges.</summary>
  private const double CameraFitMargin = 1.25;

  private const double MetresPerKilometre = 1000;

  private const double RadiusCircleStrokeThickness = 2;

  /// <summary>How long to wait for the native map before showing the designed layer instead.</summary>
  private const int NativeMapFallbackDelayMilliseconds = 4000;

  /// <summary>Height of the selection sheet as a share of the page, per the interaction spec.</summary>
  private const double SheetShareOfPage = 0.44;

  private const double SheetBackdropOpacity = 0.1;

  private const double ModalBackdropOpacity = 0.44;

  private const double RadiusStepKm = 0.5;

  /// <summary>How far the user must drag the sheet's handle before releasing dismisses it.</summary>
  private const double SheetSwipeDismissFraction = 0.18;

  private const int MinSheetHeight = 320;

  private const int MaxSheetListRowsAnimated = 8;

  private static readonly CultureInfo ThaiCulture = CultureInfo.GetCultureInfo("th-TH");

  /// <summary>The page colour, matching the map paper (and the strip left behind the transparent status bar).</summary>
  private static readonly Color MapPaper = Color.FromArgb("#F4F3F1");

  /// <summary>Map paper dimmed by the modal scrim, so the status-bar strip dims with the rest of the screen.</summary>
  private static readonly Color DimmedMapPaper = Color.FromArgb("#898887");

  private readonly RadarViewModel _viewModel;

  private readonly MapCircle _radiusCircle;

  private readonly Dictionary<Guid, MapMarker> _markers = new();

  private readonly ObservableCollection<RadarEventRow> _rows = [];

  private readonly bool _hasMapApiKey = MapApiKey.IsConfigured();

  /// <summary>Last overlay-targeted visibility, so repeated chrome updates do not replay entrances.</summary>
  private readonly Dictionary<VisualElement, int> _overlayVersions = new();

  /// <summary>Serialises the show/hide animation per overlay so two chrome updates cannot fight over it.</summary>
  private readonly Dictionary<VisualElement, SemaphoreSlim> _overlayLocks = new();

  private Point _center = new(RadarDefaults.Thonglor.Latitude, RadarDefaults.Thonglor.Longitude);

  private double _radiusKm = RadarDefaults.DefaultRadiusKm;

  private bool _isMapReady;

  private bool _isTrackingViewModel;

  private bool _hasAnimatedControls;

  private int _sheetAnimationVersion;

  private bool _isSheetOpen;

  private SheetMode _sheetMode = SheetMode.None;

  private Guid? _detailEventId;

  private double _sheetHeight;

  private double _sheetDragStart;

  private bool _isDraggingSheet;

  private bool _isRadiusModalOpen;

  private int _modalVersion;

  private double _pendingRadiusKm;

  private GenreDto? _pendingGenre;

  private bool _isTabBarHiddenByModal;

  /// <summary>Client-side radius filter over the loaded events; the pins/rows must match this set.</summary>
  private HashSet<Guid> _visibleEventIds = [];

  private bool _isRadiusSearchPending;

  private int _countVersion;

  private int _listFilterVersion;

  private int _radiusCircleAnimationVersion;

  public RadarPage()
  {
    InitializeComponent();

    _viewModel = ServiceHelper.Get<RadarViewModel>();
    BindingContext = _viewModel;

    BindableLayout.SetItemsSource(SheetRows, _rows);

    ModalRadiusSlider.Minimum = RadarDefaults.MinRadiusKm;
    ModalRadiusSlider.Maximum = RadarDefaults.MaxRadiusKm;
    ModalRadiusSlider.Step = RadiusStepKm;
    ModalRadiusSlider.Value = _viewModel.RadiusKm;
    ModalRadiusSlider.ValueChanged += OnModalRadiusChanged;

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
    FallbackMap.MapTapped += OnFallbackMapTapped;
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

    RadiusValueLabel.Text = FormatRadius(_viewModel.RadiusKm);
    UpdateLocationLabel();

    _viewModel.AttachMap(this);
    UpdateChrome();

    Root.SizeChanged += OnRootSizeChanged;
  }

  public event EventHandler<Guid>? PinSelected;

  private enum SheetMode
  {
    None,
    List,
    Detail,
  }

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
        // The selection sheet is the radar's own detail surface; the native info window would duplicate it.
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
    RebuildFallbackPins();
  }

  public void SelectPin(Guid? eventId)
  {
    FallbackMap.SetSelected(eventId);

    if (!_isMapReady)
    {
      return;
    }

    MapView.SelectedPin = eventId is { } id && _markers.TryGetValue(id, out var marker) ? marker : null;
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();

    if (!_isTrackingViewModel)
    {
      _viewModel.PropertyChanged += OnViewModelPropertyChanged;
      _viewModel.Events.CollectionChanged += OnEventsCollectionChanged;
      _viewModel.Genres.CollectionChanged += OnGenresCollectionChanged;
      _isTrackingViewModel = true;
    }

    UpdateChrome();
    UpdateLocationLabel();
    RestoreSheetIfNeeded();

    if (!_hasAnimatedControls)
    {
      _hasAnimatedControls = true;
      CozyMotion.Fire(AnimateControlsInAsync);
    }

    // Start the load last: OnAppearingAsync raises IsBusy before its first await, so the chrome is computed
    // with a busy view model and the empty state does not flash on a cold start.
    _ = _viewModel.OnAppearingAsync();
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

    // Radars can be left through Shell navigation while the modal is open; never leave the tab bar hidden.
    if (_isRadiusModalOpen)
    {
      _isRadiusModalOpen = false;
      RadiusModal.IsVisible = false;
      RadiusScrim.Opacity = 0;
      RadiusSheet.TranslationY = 0;
    }

    if (_isTabBarHiddenByModal)
    {
      _isTabBarHiddenByModal = false;
      Shell.SetTabBarIsVisible(this, true);
    }

    BackgroundColor = MapPaper;

    base.OnDisappearing();
  }

  private void OnRootSizeChanged(object? sender, EventArgs e)
  {
    if (Root.Height <= 0)
    {
      return;
    }

    var height = Math.Max(MinSheetHeight, Math.Round(Root.Height * SheetShareOfPage));

    if (Math.Abs(height - _sheetHeight) < 0.5)
    {
      return;
    }

    _sheetHeight = height;
    SelectionSheetHost.HeightRequest = height;
  }

  private async Task AnimateControlsInAsync()
  {
    var animations = new List<Task>
    {
      CozyMotion.FadeSlideInAsync(TopControls, -12, CozyMotion.Base),
    };

    await Task.WhenAll(animations);
  }

  // ─────────────────────────── map plumbing (IMapSurface + native map) ───────────────────────────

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

    if (_detailEventId is { } id && _markers.TryGetValue(id, out var marker))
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

  private void OnFallbackMapTapped(object? sender, EventArgs e)
  {
    if (_isSheetOpen)
    {
      CozyMotion.Fire(() => CloseSheetAsync(clearSelection: true));
    }
  }

  private async Task ShowFallbackWhenMapIsSlowAsync()
  {
    await Task.Delay(NativeMapFallbackDelayMilliseconds);

    if (!_isMapReady)
    {
      MapView.IsVisible = false;
      FallbackMap.IsVisible = true;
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

  // ─────────────────────────── view-model observation ───────────────────────────

  private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    switch (e.PropertyName)
    {
      case nameof(RadarViewModel.RadiusKm):
        SyncRadiusFromViewModel();
        break;
      case nameof(RadarViewModel.IsSampleLocation):
        FallbackMap.SetSampleLocation(_viewModel.IsSampleLocation);
        UpdateLocationLabel();
        break;
      case nameof(RadarViewModel.SelectedEvent):
        OnSelectedEventChanged();
        break;
      case nameof(RadarViewModel.DetailSchedule):
        if (_isSheetOpen && _sheetMode == SheetMode.Detail)
        {
          PopulateScheduleRows(animated: true);
        }

        break;
      case nameof(RadarViewModel.SelectedGenre):
        if (_isRadiusModalOpen)
        {
          RefreshModalChipStyles(animate: false);
        }

        break;
    }

    UpdateChrome();
  }

  private void OnEventsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
  {
    _visibleEventIds = VisibleEventIds();
    RebuildRows();
    UpdateChrome();

    if (_isSheetOpen && _sheetMode == SheetMode.List)
    {
      CozyMotion.Fire(AnimateListRowsAsync);
    }
  }

  private void OnGenresCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
  {
    if (_isRadiusModalOpen)
    {
      RebuildModalChips();
    }
  }

  private void OnSelectedEventChanged()
  {
    var selected = _viewModel.SelectedEvent;

    if (selected is null)
    {
      // Closed from the view-model side; collapse the sheet if it is still up, without re-entering the VM.
      if (_isSheetOpen && _sheetMode == SheetMode.Detail)
      {
        CozyMotion.Fire(() => CloseSheetAsync(clearSelection: false));
      }

      return;
    }

    var previousId = _detailEventId;
    _detailEventId = selected.Id;
    CozyMotion.Fire(() => ShowDetailAsync(selected, previousId));
  }

  // ─────────────────────────── selection sheet ───────────────────────────

  private async Task ShowDetailAsync(RadarEvent radarEvent, Guid? previousEventId)
  {
    var version = ++_sheetAnimationVersion;
    var wasOpen = _isSheetOpen;
    var previousMode = _sheetMode;
    var isSameDetail = wasOpen && previousMode == SheetMode.Detail && previousEventId == radarEvent.Id;

    _isSheetOpen = true;
    _sheetMode = SheetMode.Detail;

    if (isSameDetail)
    {
      return;
    }

    if (!wasOpen)
    {
      PopulateDetail(radarEvent);
      PopulateScheduleRows(animated: false);
      await OpenSheetAsync(SheetDetailContent, staggerListRows: false);

      if (version != _sheetAnimationVersion)
      {
        return;
      }

      await AnimateDetailRowsAsync();
      return;
    }

    FallbackMap.SetSheetFraction(SheetShareOfPage);
    var outgoing = previousMode == SheetMode.List ? (View)SheetListContent : SheetDetailContent;

    await CozyMotion.SwapAsync(outgoing, SheetDetailContent, () =>
    {
      PopulateDetail(radarEvent);
      PopulateScheduleRows(animated: false);
    });

    if (version != _sheetAnimationVersion)
    {
      return;
    }

    await AnimateDetailRowsAsync();
  }

  private async Task ShowListAsync()
  {
    var version = ++_sheetAnimationVersion;
    var wasOpen = _isSheetOpen;
    var previousMode = _sheetMode;

    _isSheetOpen = true;
    _sheetMode = SheetMode.List;
    _detailEventId = null;
    RebuildRows();

    if (!wasOpen)
    {
      await OpenSheetAsync(SheetListContent, staggerListRows: true);
      return;
    }

    if (previousMode == SheetMode.Detail)
    {
      FallbackMap.SetSheetFraction(SheetShareOfPage);
      await CozyMotion.SwapAsync(SheetDetailContent, SheetListContent, static () => { });

      if (version != _sheetAnimationVersion)
      {
        return;
      }
    }

    await AnimateListRowsAsync();
  }

  private async Task OpenSheetAsync(View content, bool staggerListRows)
  {
    EnsureSheetHeight();
    ShowSheetContent(content);
    FallbackMap.SetSheetFraction(SheetShareOfPage);

    SelectionSheetHost.IsVisible = true;
    SheetBackdrop.IsVisible = true;
    SheetBackdrop.Opacity = 0;
    SelectionSheet.TranslationY = _sheetHeight;

    CozyMotion.Fire(() => SetOverlayVisibleAsync(JobCountPill, false));

    await Task.WhenAll(
      CozyMotion.SlideUpAsync(SelectionSheet, _sheetHeight, CozyMotion.Sheet),
      CozyMotion.FadeAsync(SheetBackdrop, 0, SheetBackdropOpacity, CozyMotion.Base, CozyMotion.Soft));

    if (staggerListRows)
    {
      await AnimateListRowsAsync();
    }
  }

  private async Task CloseSheetAsync(bool clearSelection)
  {
    if (!_isSheetOpen)
    {
      return;
    }

    var version = ++_sheetAnimationVersion;
    _isSheetOpen = false;
    _sheetMode = SheetMode.None;
    _detailEventId = null;
    FallbackMap.SetSheetFraction(0);

    await Task.WhenAll(
      CozyMotion.SlideDownAsync(SelectionSheet, _sheetHeight * 1.15, CozyMotion.Base + 60, CozyMotion.Exit),
      CozyMotion.FadeAsync(SheetBackdrop, SheetBackdrop.Opacity, 0, CozyMotion.Base, CozyMotion.Soft));

    if (version != _sheetAnimationVersion)
    {
      return;
    }

    SelectionSheetHost.IsVisible = false;
    SheetBackdrop.IsVisible = false;
    SheetBackdrop.Opacity = 0;
    SelectionSheet.TranslationY = 0;
    UpdateChrome();

    if (clearSelection && _viewModel.SelectedEvent is not null)
    {
      await _viewModel.SelectEventAsync(null);
    }
  }

  private void ShowSheetContent(View content)
  {
    SheetListContent.IsVisible = ReferenceEquals(content, SheetListContent);
    SheetDetailContent.IsVisible = ReferenceEquals(content, SheetDetailContent);
    content.Opacity = 1;
    content.TranslationY = 0;
  }

  private void RestoreSheetIfNeeded()
  {
    if (_isSheetOpen || _viewModel.SelectedEvent is not { } selected)
    {
      return;
    }

    _detailEventId = selected.Id;
    _sheetMode = SheetMode.Detail;
    _isSheetOpen = true;
    PopulateDetail(selected);
    PopulateScheduleRows(animated: false);
    EnsureSheetHeight();
    ShowSheetContent(SheetDetailContent);
    FallbackMap.SetSheetFraction(SheetShareOfPage);
    SelectionSheetHost.IsVisible = true;
    SheetBackdrop.IsVisible = true;
    SheetBackdrop.Opacity = SheetBackdropOpacity;
    SelectionSheet.TranslationY = 0;
  }

  private void EnsureSheetHeight()
  {
    if (_sheetHeight > 0)
    {
      return;
    }

    var pageHeight = Root.Height > 0 ? Root.Height : (Window?.Height ?? 800);
    _sheetHeight = Math.Max(MinSheetHeight, Math.Round(pageHeight * SheetShareOfPage));
    SelectionSheetHost.HeightRequest = _sheetHeight;
  }

  private async Task AnimateListRowsAsync()
  {
    var rows = SheetRows.Children.OfType<VisualElement>().Take(MaxSheetListRowsAnimated * 2).ToList();
    await CozyMotion.StaggerInAsync(rows, 8, CozyMotion.Base, 30, MaxSheetListRowsAnimated);
  }

  private async Task AnimateDetailRowsAsync()
  {
    var rows = DetailScheduleRows.Children.OfType<VisualElement>().ToList();
    await CozyMotion.StaggerInAsync(rows, 8, CozyMotion.Base, 30, 6);
  }

  private async void OnCloseSheetClicked(object? sender, EventArgs e)
  {
    await CozyMotion.PressScaleAsync(SheetCloseButton);
    await CloseSheetAsync(clearSelection: true);
  }

  private void OnJobPillTapped(object? sender, TappedEventArgs e)
  {
    CozyMotion.Fire(() => CozyMotion.PressScaleAsync(JobCountPill));
    CozyMotion.Fire(ShowListAsync);
  }

  private async void OnEventRowTapped(object? sender, TappedEventArgs e)
  {
    if (e.Parameter is not RadarEventRow row)
    {
      return;
    }

    await _viewModel.SelectEventAsync(row.Event);
  }

  private void OnSheetHandlePanUpdated(object? sender, PanUpdatedEventArgs e)
  {
    if (!_isSheetOpen)
    {
      return;
    }

    switch (e.StatusType)
    {
      case GestureStatus.Started:
        _isDraggingSheet = true;
        SelectionSheet.CancelAnimations();
        _sheetDragStart = SelectionSheet.TranslationY;
        break;

      case GestureStatus.Running when _isDraggingSheet:
        var offset = Math.Max(0, _sheetDragStart + e.TotalY);
        SelectionSheet.TranslationY = offset;
        SheetBackdrop.Opacity = Math.Max(
          0,
          SheetBackdropOpacity * (1 - (offset / Math.Max(1, _sheetHeight))));
        break;

      case GestureStatus.Completed or GestureStatus.Canceled when _isDraggingSheet:
        _isDraggingSheet = false;

        if (e.StatusType == GestureStatus.Completed && SelectionSheet.TranslationY > _sheetHeight * SheetSwipeDismissFraction)
        {
          CozyMotion.Fire(() => CloseSheetAsync(clearSelection: true));
          break;
        }

        CozyMotion.Fire(async () =>
        {
          await CozyMotion.SlideUpAsync(SelectionSheet, SelectionSheet.TranslationY, CozyMotion.Base, CozyMotion.Enter);
          await CozyMotion.FadeAsync(SheetBackdrop, SheetBackdrop.Opacity, SheetBackdropOpacity, CozyMotion.Base);
        });

        break;
    }
  }

  // ─────────────────────────── radius modal ───────────────────────────

  private async void OnRadiusButtonClicked(object? sender, EventArgs e)
  {
    await CozyMotion.PressScaleAsync(RadiusButton);
    await OpenRadiusModalAsync();
  }

  private void OnLocateClicked(object? sender, EventArgs e)
  {
    CozyMotion.Fire(() => CozyMotion.PressScaleAsync(LocateButton));
    _viewModel.LocateCommand.Execute(null);
  }

  private async Task OpenRadiusModalAsync()
  {
    if (_isRadiusModalOpen)
    {
      return;
    }

    _isRadiusModalOpen = true;
    _pendingRadiusKm = _viewModel.RadiusKm;
    _pendingGenre = _viewModel.SelectedGenre;
    ModalRadiusSlider.Value = _pendingRadiusKm;
    RadiusValueLabel.Text = FormatRadius(_pendingRadiusKm);
    RebuildModalChips();
    RefreshModalChipStyles(animate: false);

    // A modal screen: tuck the tab bar away so the scrim dims the whole screen, not just the page.
    _isTabBarHiddenByModal = true;
    Shell.SetTabBarIsVisible(this, false);
    BackgroundColor = DimmedMapPaper;
    await Task.Delay(30);

    RadiusModal.IsVisible = true;
    RadiusScrim.Opacity = 0;
    var from = RadiusModal.Height > 0 ? RadiusModal.Height : 900;
    RadiusSheet.TranslationY = from;

    await Task.WhenAll(
      CozyMotion.SlideUpAsync(RadiusSheet, from, CozyMotion.Modal),
      CozyMotion.FadeAsync(RadiusScrim, 0, ModalBackdropOpacity, CozyMotion.Modal, CozyMotion.Soft));

    CozyMotion.Fire(() => SetOverlayVisibleAsync(JobCountPill, false));
  }

  private async Task CloseRadiusModalAsync(bool apply)
  {
    if (!_isRadiusModalOpen)
    {
      return;
    }

    var version = ++_modalVersion;
    _isRadiusModalOpen = false;

    var to = RadiusModal.Height > 0 ? RadiusModal.Height : 900;
    RadiusSheet.TranslationY = Math.Min(RadiusSheet.TranslationY, 0);

    await Task.WhenAll(
      CozyMotion.SlideDownAsync(RadiusSheet, to, CozyMotion.Base + 60, CozyMotion.Exit),
      CozyMotion.FadeAsync(RadiusScrim, RadiusScrim.Opacity, 0, CozyMotion.Base, CozyMotion.Soft));

    if (version != _modalVersion)
    {
      return;
    }

    RadiusModal.IsVisible = false;
    RadiusSheet.TranslationY = 0;
    RadiusScrim.Opacity = 0;

    if (_isTabBarHiddenByModal)
    {
      _isTabBarHiddenByModal = false;
      Shell.SetTabBarIsVisible(this, true);
    }

    BackgroundColor = MapPaper;

    if (apply)
    {
      await ApplyRadiusFilterAsync();
      return;
    }

    // Cancel: the live preview ring and pin filter revert to the applied radius.
    _pendingGenre = _viewModel.SelectedGenre;
    RevertLiveRadiusPreview();
  }

  private async Task ApplyRadiusFilterAsync()
  {
    var radiusChanged = Math.Abs(_pendingRadiusKm - _viewModel.RadiusKm) > 0.001;
    var genreChanged = _pendingGenre?.Id != _viewModel.SelectedGenre?.Id;

    // Growing the radius asks for events the loaded set may not contain: show "…" until the API answers.
    _isRadiusSearchPending = radiusChanged && _pendingRadiusKm > _viewModel.RadiusKm;
    CozyMotion.Fire(UpdateCountLabelsAsync);

    Task? radiusTask = null;

    if (radiusChanged)
    {
      // RadiusKm is set synchronously before the debounce; a genre change below cancels the debounce and
      // searches immediately with the new radius, so the API is still hit only once.
      radiusTask = _viewModel.SetRadiusAsync(_pendingRadiusKm);
    }

    if (genreChanged)
    {
      await _viewModel.SelectGenreAsync(_pendingGenre);
    }
    else if (radiusTask is not null)
    {
      await radiusTask;
    }

    _isRadiusSearchPending = false;
    UpdateChrome();
  }

  private void OnModalRadiusChanged(object? sender, double value)
  {
    if (!_isRadiusModalOpen)
    {
      return;
    }

    _pendingRadiusKm = value;
    RadiusValueLabel.Text = FormatRadius(value);

    // Live preview on the map behind the dim scrim: the ring tweens, the loaded events are filtered by
    // distance immediately and the pins enter/exit — no API call until the drag settles and แสดงผล is hit.
    FallbackMap.AnimateRadius(value);
    AnimateNativeRadius(value);
    CozyMotion.Fire(ApplyLiveRadiusPreviewAsync);
    CozyMotion.Fire(() => CozyMotion.ScaleBounceAsync(RadiusValueLabel, 1.03));
  }

  private void OnRadiusBackdropTapped(object? sender, TappedEventArgs e) =>
    CozyMotion.Fire(() => CloseRadiusModalAsync(apply: false));

  private void OnRadiusCloseClicked(object? sender, EventArgs e) =>
    CozyMotion.Fire(() => CloseRadiusModalAsync(apply: false));

  private async void OnApplyRadiusClicked(object? sender, EventArgs e)
  {
    await CozyMotion.PressScaleAsync(ApplyRadiusButton);
    await CloseRadiusModalAsync(apply: true);
  }

  private void OnModalGenreChipClicked(object? sender, EventArgs e)
  {
    if (sender is not Button button)
    {
      return;
    }

    _pendingGenre = button.CommandParameter as GenreDto;

    foreach (var chip in ModalGenreChips.Children.OfType<Button>())
    {
      var isSelected = ReferenceEquals(chip, button);

      if (isSelected)
      {
        CozyMotion.Fire(() => CozyMotion.SelectChipAsync(chip, () => ApplyChipStyle(chip, true)));
      }
      else
      {
        ApplyChipStyle(chip, false);
      }
    }
  }

  private void RebuildModalChips()
  {
    if (!_isRadiusModalOpen)
    {
      return;
    }

    ModalGenreChips.Children.Clear();
    ModalGenreChips.Children.Add(BuildGenreChip(null, "ทั้งหมด"));

    foreach (var genre in _viewModel.Genres)
    {
      ModalGenreChips.Children.Add(BuildGenreChip(genre, genre.Name));
    }
  }

  private Button BuildGenreChip(GenreDto? genre, string text)
  {
    var isSelected = genre is null ? _pendingGenre is null : _pendingGenre?.Id == genre.Id;
    var chip = new Button
    {
      Text = text,
      CommandParameter = genre,
      Margin = new Thickness(0, 0, 8, 8),
      Padding = new Thickness(14, 0),
      HeightRequest = 36,
      FontSize = 12,
      CornerRadius = 18,
      BorderWidth = 1,
    };

    chip.Clicked += OnModalGenreChipClicked;
    ApplyChipStyle(chip, isSelected);
    return chip;
  }

  private void RefreshModalChipStyles(bool animate)
  {
    foreach (var chip in ModalGenreChips.Children.OfType<Button>())
    {
      var genre = chip.CommandParameter as GenreDto;
      var isSelected = genre is null ? _pendingGenre is null : _pendingGenre?.Id == genre.Id;

      if (animate)
      {
        CozyMotion.Fire(() => CozyMotion.SelectChipAsync(chip, () => ApplyChipStyle(chip, isSelected)));
      }
      else
      {
        ApplyChipStyle(chip, isSelected);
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

  private void SyncRadiusFromViewModel()
  {
    _radiusKm = _viewModel.RadiusKm;

    if (!_isRadiusModalOpen)
    {
      if (Math.Abs(ModalRadiusSlider.Value - _radiusKm) > 0.001)
      {
        ModalRadiusSlider.Value = _radiusKm;
      }

      RadiusValueLabel.Text = FormatRadius(_radiusKm);
    }
  }

  // ─────────────────────────── content population ───────────────────────────

  private void RebuildRows()
  {
    _rows.Clear();

    foreach (var radarEvent in _viewModel.Events.Where(item => _visibleEventIds.Contains(item.Id)))
    {
      _rows.Add(new RadarEventRow(radarEvent, ResolveGenreName(radarEvent)));
    }
  }

  private void RebuildFallbackPins()
  {
    var allPins = _viewModel.Events
      .Select(radarEvent => new FallbackMapPin(
        radarEvent.Id,
        radarEvent.ArtistName,
        radarEvent.VenueName,
        FormatPinMeta(radarEvent),
        radarEvent.ArtistImageUrl,
        radarEvent.Latitude,
        radarEvent.Longitude))
      .ToArray();

    FallbackMap.SetPins(allPins);

    // Reconcile the freshly loaded result with the radius the search ran with, so a pin outside the
    // current radius can never be visible, even if the API returns a wider result.
    _visibleEventIds = VisibleEventIds();
    FallbackMap.SetPinVisibility(_visibleEventIds, animate: true);
    FallbackMap.SetSelected(_viewModel.SelectedEvent?.Id);
    ApplyNativePinVisibility(_visibleEventIds);
  }

  /// <summary>The radius the client-side filter currently uses: the staged one while the modal is open.</summary>
  private double PreviewRadiusKm => _isRadiusModalOpen ? _pendingRadiusKm : _viewModel.RadiusKm;

  private HashSet<Guid> VisibleEventIds() =>
    _viewModel.Events
      .Where(radarEvent => radarEvent.DistanceKm <= PreviewRadiusKm + 0.05)
      .Select(radarEvent => radarEvent.Id)
      .ToHashSet();

  /// <summary>
  /// The live drag preview: filters the already-loaded events by distance on every slider tick, animates
  /// the pins in/out, tweens the dashed ring and updates the counts — without waiting for the API search.
  /// </summary>
  private async Task ApplyLiveRadiusPreviewAsync()
  {
    var visibleIds = VisibleEventIds();
    _visibleEventIds = visibleIds;

    FallbackMap.SetPinVisibility(visibleIds, animate: true);
    ApplyNativePinVisibility(visibleIds);

    if (_isSheetOpen && _sheetMode == SheetMode.List)
    {
      await RefreshListRowsForFilterAsync(visibleIds);
    }

    var shouldCloseDetail = _isSheetOpen
      && _sheetMode == SheetMode.Detail
      && _detailEventId is { } detailId
      && !visibleIds.Contains(detailId);

    CozyMotion.Fire(UpdateCountLabelsAsync);

    if (shouldCloseDetail)
    {
      // The selected pin just fell outside the radius: the sheet would describe an invisible pin.
      await CloseSheetAsync(clearSelection: true);
    }
  }

  /// <summary>
  /// Rebuilds the list sheet for a live radius change: rows outside the radius fade out first, then the
  /// filtered rows stagger back in, so the header and rows track the pins.
  /// </summary>
  private async Task RefreshListRowsForFilterAsync(IReadOnlyCollection<Guid> visibleIds)
  {
    var version = ++_listFilterVersion;
    var exiting = SheetRows.Children
      .OfType<VisualElement>()
      .Where(child => child.BindingContext is RadarEventRow row && !visibleIds.Contains(row.Event.Id))
      .ToList();

    if (exiting.Count > 0)
    {
      await Task.WhenAll(exiting.Select(child => child.FadeToAsync(0, 120, CozyMotion.Exit)));

      if (version != _listFilterVersion)
      {
        return;
      }
    }

    RebuildRows();
    await AnimateListRowsAsync();
  }

  private void ApplyNativePinVisibility(IReadOnlyCollection<Guid> visibleIds)
  {
    if (!_isMapReady)
    {
      return;
    }

    var markers = _markers
      .Where(pair => visibleIds.Contains(pair.Key))
      .Select(pair => pair.Value)
      .ToList();

    MapView.Pins = markers;

    if (_viewModel.SelectedEvent is { } selected
      && visibleIds.Contains(selected.Id)
      && _markers.TryGetValue(selected.Id, out var selectedMarker))
    {
      MapView.SelectedPin = selectedMarker;
    }
  }

  private void AnimateNativeRadius(double radiusKm)
  {
    if (!_isMapReady)
    {
      return;
    }

    var version = ++_radiusCircleAnimationVersion;

    CozyMotion.Fire(async () =>
    {
      var from = _radiusCircle.Radius / MetresPerKilometre;
      var start = Environment.TickCount64;

      while (true)
      {
        var progress = Math.Min(1, (Environment.TickCount64 - start) / (double)CozyMotion.Base);
        var eased = CozyMotion.Soft.Ease(progress);

        if (version != _radiusCircleAnimationVersion)
        {
          return;
        }

        _radiusCircle.Radius = (from + ((radiusKm - from) * eased)) * MetresPerKilometre;

        if (progress >= 1)
        {
          return;
        }

        await Task.Delay(16);
      }
    });
  }

  private void RevertLiveRadiusPreview()
  {
    ++_radiusCircleAnimationVersion;
    FallbackMap.RevertRadius(_viewModel.RadiusKm);
    _radiusCircle.Radius = _viewModel.RadiusKm * MetresPerKilometre;
    _visibleEventIds = VisibleEventIds();
    FallbackMap.SetPinVisibility(_visibleEventIds, animate: true);
    ApplyNativePinVisibility(_visibleEventIds);
    RebuildRows();
    CozyMotion.Fire(AnimateListRowsAsync);
    CozyMotion.Fire(UpdateCountLabelsAsync);
    UpdateChrome();
  }

  private void PopulateDetail(RadarEvent radarEvent)
  {
    DetailArtistLabel.Text = radarEvent.ArtistName;
    DetailVenueLabel.Text = radarEvent.VenueName;
    DetailAreaLabel.Text = string.IsNullOrWhiteSpace(radarEvent.VenueArea) ? string.Empty : $" · {radarEvent.VenueArea}";
    DetailDateLabel.Text = FormatThaiSchedule(radarEvent.StartsAt);
    DetailPriceLabel.Text = FormatPrice(radarEvent.PriceFrom);
    DetailDistanceLabel.Text = $"ห่าง {radarEvent.DistanceKm:0.0} กม.";
    DetailHeroImage.Source = TryCreateImageSource(radarEvent.ArtistImageUrl);

    CozyMotion.Fire(async () => await DetailScrollView.ScrollToAsync(0, 0, false));
  }

  private void PopulateScheduleRows(bool animated)
  {
    DetailScheduleRows.Children.Clear();

    var schedule = _viewModel.DetailSchedule;
    DetailScheduleTitle.IsVisible = schedule.Count > 0;

    foreach (var gig in schedule)
    {
      var row = new Border
      {
        BackgroundColor = Color.FromArgb("#F5F5F7"),
        Padding = new Thickness(12, 10),
        StrokeThickness = 0,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        Content = BuildScheduleRowContent(gig),
      };

      DetailScheduleRows.Children.Add(row);
    }

    if (animated && DetailScheduleRows.Children.Count > 0)
    {
      CozyMotion.Fire(AnimateDetailRowsAsync);
    }
  }

  private static Grid BuildScheduleRowContent(Cozy.Contracts.Features.Gigs.GetVenueSchedule.ScheduleGig gig)
  {
    var grid = new Grid
    {
      ColumnDefinitions =
      {
        new ColumnDefinition(GridLength.Auto),
        new ColumnDefinition(GridLength.Star),
      },
      ColumnSpacing = 10,
    };

    var time = new Label
    {
      Text = gig.StartsAt.ToString("HH:mm", CultureInfo.InvariantCulture),
      FontFamily = "GoogleSansBold",
      FontSize = 13,
      VerticalOptions = LayoutOptions.Center,
    };

    var title = new Label
    {
      Text = gig.Title,
      FontSize = 13,
      LineBreakMode = LineBreakMode.TailTruncation,
      VerticalOptions = LayoutOptions.Center,
    };

    grid.Add(time);
    grid.Add(title, 1);
    return grid;
  }

  private void UpdateChrome()
  {
    CozyMotion.Fire(() => SetOverlayVisibleAsync(LoadingChip, _viewModel.IsBusy && !_viewModel.HasError));
    CozyMotion.Fire(() => SetOverlayVisibleAsync(ErrorBanner, _viewModel.HasError));

    var hasEvents = _visibleEventIds.Count > 0;
    CozyMotion.Fire(() => SetOverlayVisibleAsync(
      EmptyStateCard,
      !_viewModel.IsBusy && !_viewModel.HasError && !hasEvents && !_isSheetOpen));

    CozyMotion.Fire(UpdateCountLabelsAsync);
    CozyMotion.Fire(UpdateJobPillAsync);
  }

  /// <summary>
  /// Writes the live event count into the pill and the sheet header with a 120 ms fade/slide. While a larger
  /// radius is still being fetched the count is unknown and shows "…"; the labels keep their slots so the
  /// pill does not jump.
  /// </summary>
  private async Task UpdateCountLabelsAsync()
  {
    var unknown = _isRadiusSearchPending
      || (_isRadiusModalOpen && _pendingRadiusKm > _viewModel.RadiusKm + 0.001);
    var value = unknown ? "…" : _visibleEventIds.Count.ToString(CultureInfo.InvariantCulture);
    var pillText = $"{value} งานในรัศมีนี้";
    var sheetText = $"{value} งาน";

    if (JobCountLabel.Text == pillText && SheetCountLabel.Text == sheetText)
    {
      return;
    }

    var version = ++_countVersion;
    JobCountLabel.CancelAnimations();
    SheetCountLabel.CancelAnimations();

    await Task.WhenAll(
      JobCountLabel.FadeToAsync(0.2, 60, CozyMotion.Soft),
      SheetCountLabel.FadeToAsync(0.2, 60, CozyMotion.Soft));

    if (version != _countVersion)
    {
      return;
    }

    JobCountLabel.Text = pillText;
    SheetCountLabel.Text = sheetText;

    await Task.WhenAll(
      JobCountLabel.FadeToAsync(1, 60, CozyMotion.Soft),
      SheetCountLabel.FadeToAsync(1, 60, CozyMotion.Soft));
  }

  private async Task UpdateJobPillAsync()
  {
    var shouldShow = _visibleEventIds.Count > 0 && !_isSheetOpen && !_isRadiusModalOpen;
    await SetOverlayVisibleAsync(JobCountPill, shouldShow);
  }

  private async Task SetOverlayVisibleAsync(VisualElement view, bool visible)
  {
    var version = _overlayVersions.TryGetValue(view, out var current) ? current + 1 : 1;
    _overlayVersions[view] = version;

    if (!_overlayLocks.TryGetValue(view, out var gate))
    {
      gate = new SemaphoreSlim(1, 1);
      _overlayLocks[view] = gate;
    }

    await gate.WaitAsync().ConfigureAwait(true);

    try
    {
      // A newer chrome update arrived while this one was queued: let the newer one own the final state.
      if (!_overlayVersions.TryGetValue(view, out var latest) || latest != version)
      {
        return;
      }

      if (visible)
      {
        if (view.IsVisible && view.Opacity >= 1)
        {
          view.TranslationY = 0;
          return;
        }

        view.IsVisible = true;
        await CozyMotion.FadeSlideInAsync(view, 8, CozyMotion.Base);
      }
      else
      {
        if (!view.IsVisible)
        {
          return;
        }

        await CozyMotion.FadeOutAsync(view, CozyMotion.Fast);
      }

      if (!_overlayVersions.TryGetValue(view, out var done) || done != version)
      {
        return;
      }

      view.Opacity = 1;
      view.TranslationY = 0;
      view.IsVisible = visible;
    }
    finally
    {
      gate.Release();
    }
  }

  private void UpdateLocationLabel() =>
    LocationLabel.Text = _viewModel.IsSampleLocation ? "ทองหล่อ, กรุงเทพฯ" : "ตำแหน่งของคุณ";

  private string? ResolveGenreName(RadarEvent radarEvent) =>
    radarEvent.GenreIds
      .Select(genreId => _viewModel.Genres.FirstOrDefault(genre => genre.Id == genreId)?.Name)
      .FirstOrDefault(name => name is not null);

  private static string FormatPinMeta(RadarEvent radarEvent) =>
    $"{radarEvent.StartsAt.ToString("HH:mm", CultureInfo.InvariantCulture)} · "
    + (radarEvent.PriceFrom is decimal price ? $"฿{price:0}" : "เข้าฟรี");

  private static string FormatThaiSchedule(DateTime startsAt) =>
    startsAt.ToString("ddd d MMM", ThaiCulture)
    + $" · {startsAt.ToString("HH:mm", CultureInfo.InvariantCulture)} น.";

  private static string FormatPrice(decimal? price) => price is decimal value ? $"฿{value:0}" : "เข้าฟรี";

  private static string FormatRadius(double radiusKm) => radiusKm.ToString("0.0", CultureInfo.InvariantCulture);

  private static ImageSource? TryCreateImageSource(string? imageUrl) =>
    Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) ? ImageSource.FromUri(uri) : null;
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
