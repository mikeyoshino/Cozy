namespace Cozy.User.App.Features.Radar;

using System.ComponentModel;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Map;
using Cozy.Mobile.Core.Radar;
using Cozy.Mobile.Core.Realtime;
using Cozy.Mobile.Shared;
using Cozy.User.App.Features.Bookings;

public partial class RadarPage : ContentPage, IMapSurface
{
  private readonly RadarViewModel _viewModel = ServiceHelper.Get<RadarViewModel>();
  private IReadOnlyList<MapPin> _pins = [];
  private bool _visible;
  private bool _renderPending;
  private Guid? _focused;
  private bool _listing;
  private readonly FallbackMapView _fallback = new();

  public RadarPage()
  {
    InitializeComponent();
    BindingContext = _viewModel;
    ConfigureMap();
    _viewModel.AttachMap(this);
    _fallback.PinTapped += (_, id) => PinSelected?.Invoke(this, id);
    _fallback.GroupTapped += (_, _) => ShowNearby();
    _fallback.MapTapped += (_, _) => CloseSheet();
    if (!_mapConfigured) { MapHost.Children.Add(_fallback); }
    FilterButton.SetValue(SemanticProperties.DescriptionProperty, RadarText.Get("Filters"));
    SizeChanged += (_, _) => { FitSearchArea(); QueueRender(); };
  }

  public event EventHandler<Guid>? PinSelected;
  internal void PrepareDocument(IMauiContext context) { }

  public void SetCenter(double latitude, double longitude)
  {
    _fallback.SetCenter(latitude, longitude);
    FitSearchArea();
    QueueRender();
  }

  public void SetRadius(double radiusKm)
  {
    _fallback.SetRadius(radiusKm);
    FitSearchArea();
    QueueRender();
  }

  public void SetPins(IReadOnlyList<MapPin> pins)
  {
    _pins = pins;
    _fallback.SetPins(pins, pins.Select(pin => pin.VenueId).ToHashSet());
    QueueRender();
  }

  public void SelectPin(Guid? venueId)
  {
    if (_focused != venueId)
    {
      _focused = venueId;
      _fallback.SetSelected(_pins.FirstOrDefault(pin => pin.VenueId == venueId));
      if (venueId.HasValue) { FocusVenue(venueId.Value); } else { FitSearchArea(); }
    }
    QueueRender();
  }

  private void QueueRender()
  {
    if (_renderPending) { return; }
    _renderPending = true;
    Dispatcher.Dispatch(() =>
    {
      _renderPending = false;
      if (!_visible) { return; }
      UpdateNativePins();
      MapStatus.Text = _viewModel.Error;
      MapStatus.IsVisible = _viewModel.HasError;
      NearbyButton.Text = RadarText.Get("VenueCount", _viewModel.NearbyVenues.Count);
      NearbyButton.IsVisible = !Sheet.IsVisible && _viewModel.NearbyVenues.Count > 0;
      if (_viewModel.SelectedVenue is not null) { ShowVenue(); }
      else if (_listing) { ShowNearby(); }
    });
  }

  private void OnChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (e.PropertyName is nameof(RadarViewModel.SelectedVenue) or nameof(RadarViewModel.NearbyVenues))
    {
      WatchVisibleVenues();
    }
    if (e.PropertyName == nameof(RadarViewModel.NextArtistChangeAtUtc))
    {
      ScheduleArtistDeadline();
    }
    QueueRender();
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    _visible = true;
    _viewModel.PropertyChanged += OnChanged;
    if (Window is { } window)
    {
      window.Stopped += SuspendRadar;
      window.Resumed += ResumeRadar;
    }
    StartRadar();
  }

  protected override void OnDisappearing()
  {
    _visible = false;
    _viewModel.PropertyChanged -= OnChanged;
    StopRadar();
    if (Window is { } window)
    {
      window.Stopped -= SuspendRadar;
      window.Resumed -= ResumeRadar;
    }
    base.OnDisappearing();
  }

  protected override bool OnBackButtonPressed()
  {
    if (FilterOverlay.IsVisible) { FilterOverlay.IsVisible = false; return true; }
    if (Sheet.IsVisible) { CloseSheet(); return true; }
    return base.OnBackButtonPressed();
  }

  private VenueSnapshotSession? _live;
  private IDispatcherTimer? _artistTimer;
  private DateTimeOffset? _handledArtistDeadline;
  private void SuspendRadar(object? sender, EventArgs e) => StopRadar();
  private void ResumeRadar(object? sender, EventArgs e) => StartRadar();

  private void StartRadar()
  {
    if (_live is not null)
    {
      return;
    }

    _live = new VenueSnapshotSession(ServiceHelper.Get<IVenueUpdates>());
    QueueRender();
    WatchVisibleVenues();
    ScheduleArtistDeadline();
    _ = _live.RunAsync(_viewModel.RefreshSnapshotAsync);
  }

  private void StopRadar()
  {
#if ANDROID
    _mapSymbols?.PauseAnimation();
#else
    portablePulse?.Stop();
#endif
    _artistTimer?.Stop();
    _live?.Dispose();
    _live = null;
    _viewModel.CancelVisibleRequests();
  }

  private void WatchVisibleVenues()
  {
    var ids = _viewModel.NearbyVenues.Select(venue => venue.VenueId);
    _live?.Watch(_viewModel.SelectedVenue is { } selected ? ids.Append(selected.VenueId).Distinct() : ids);
  }

  private void ScheduleArtistDeadline()
  {
    _artistTimer?.Stop();
    if (_live is null || _viewModel.NextArtistChangeAtUtc is not { } deadline || deadline == _handledArtistDeadline)
    {
      return;
    }

    if (_artistTimer is null)
    {
      _artistTimer = Dispatcher.CreateTimer();
      _artistTimer.IsRepeating = false;
      _artistTimer.Tick += (_, _) =>
      {
        if (_live is null)
        {
          return;
        }

        _handledArtistDeadline = _viewModel.NextArtistChangeAtUtc;
        _viewModel.ApplyArtistDeadline();
        _live.Request(null);
      };
    }
    var delay = deadline - DateTimeOffset.UtcNow;
    _artistTimer.Interval = delay > TimeSpan.Zero ? delay : TimeSpan.FromMilliseconds(1);
    _artistTimer.Start();
  }
}
