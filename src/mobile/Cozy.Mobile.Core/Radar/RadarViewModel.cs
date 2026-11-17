namespace Cozy.Mobile.Core.Radar;

using System.Collections.ObjectModel;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Map;
using Cozy.Mobile.Core.Mvvm;

/// <summary>
/// State and behaviour behind the radar screen: resolves the device location (falling back to the
/// Thonglor sample point), loads the genres once, searches events for the current center/radius/genre
/// and keeps an attached <see cref="IMapSurface"/> in sync with the results.
/// </summary>
/// <remarks>
/// Every user action must take effect even while another request is in flight, so the view model owns
/// its request pipeline instead of using <see cref="BaseViewModel.RunAsync"/>: event searches are
/// last-wins (the newest search cancels the previous one and always runs), and the selected-event
/// detail load has its own cancellation source so a pin tap is never dropped.
/// </remarks>
public sealed class RadarViewModel : BaseViewModel
{
  /// <summary>Radius changes are coalesced for this long before the API is asked again.</summary>
  private const int RadiusDebounceMilliseconds = 400;

  private readonly ICozyApi _api;
  private readonly ILocationProvider _location;

  private IMapSurface? _map;
  private CancellationTokenSource? _searchCancellation;
  private CancellationTokenSource? _detailCancellation;
  private CancellationTokenSource? _radiusCancellation;
  private bool _hasAppeared;
  private bool _genresLoaded;
  private GeoPoint _center = RadarDefaults.Thonglor;
  private double _radiusKm = RadarDefaults.DefaultRadiusKm;
  private bool _isSampleLocation = true;
  private GenreDto? _selectedGenre;
  private RadarEvent? _selectedEvent;
  private IReadOnlyList<ScheduleGig> _detailSchedule = [];

  public RadarViewModel(ICozyApi api, ILocationProvider location)
  {
    _api = api;
    _location = location;

    RefreshCommand = new AsyncCommand(SearchEventsAsync);
    LocateCommand = new AsyncCommand(LocateAsync);
  }

  public GeoPoint Center
  {
    get => _center;
    private set => SetProperty(ref _center, value);
  }

  public double RadiusKm
  {
    get => _radiusKm;
    private set => SetProperty(ref _radiusKm, value);
  }

  /// <summary>True while the center is the Thonglor sample point instead of the device location.</summary>
  public bool IsSampleLocation
  {
    get => _isSampleLocation;
    private set => SetProperty(ref _isSampleLocation, value);
  }

  public ObservableCollection<GenreDto> Genres { get; } = [];

  public ObservableCollection<RadarEvent> Events { get; } = [];

  /// <summary>Upcoming gigs at the venue of <see cref="SelectedEvent"/>.</summary>
  public IReadOnlyList<ScheduleGig> DetailSchedule
  {
    get => _detailSchedule;
    private set => SetProperty(ref _detailSchedule, value);
  }

  public GenreDto? SelectedGenre
  {
    get => _selectedGenre;
    private set => SetProperty(ref _selectedGenre, value);
  }

  public RadarEvent? SelectedEvent
  {
    get => _selectedEvent;
    private set => SetProperty(ref _selectedEvent, value);
  }

  public AsyncCommand RefreshCommand { get; }

  public AsyncCommand LocateCommand { get; }

  /// <summary>
  /// Gives the view model the map to keep in sync. Call it once from the page constructor, before
  /// the page appears, so the first location and event load reach the map.
  /// </summary>
  public void AttachMap(IMapSurface map)
  {
    ArgumentNullException.ThrowIfNull(map);

    if (_map is not null)
    {
      _map.PinSelected -= OnPinSelected;
    }

    _map = map;
    map.PinSelected += OnPinSelected;
    map.SetCenter(Center.Latitude, Center.Longitude);
    map.SetRadius(RadiusKm);
    map.SetPins(BuildPins());
  }

  /// <summary>First appearance only: resolve the location, load genres once, then load events.</summary>
  public override async Task OnAppearingAsync()
  {
    if (_hasAppeared)
    {
      return;
    }

    _hasAppeared = true;

    // Hold the busy flag across location + genres; the search that follows owns it from there.
    IsBusy = true;

    try
    {
      await ResolveLocationCoreAsync().ConfigureAwait(true);
      await LoadGenresCoreAsync().ConfigureAwait(true);
    }
    catch (Exception exception)
    {
      Error = exception.Message;
    }

    await SearchEventsAsync().ConfigureAwait(true);
  }

  /// <summary>
  /// Clamps the radius to the slider range, debounces the search by
  /// <see cref="RadiusDebounceMilliseconds"/> and cancels the pending delay/request as soon as a
  /// newer radius arrives, so dragging the slider fires one search for the final value.
  /// </summary>
  public async Task SetRadiusAsync(double radiusKm)
  {
    RadiusKm = Math.Clamp(radiusKm, RadarDefaults.MinRadiusKm, RadarDefaults.MaxRadiusKm);
    _map?.SetRadius(RadiusKm);

    var cancellation = StartCancellation(ref _radiusCancellation);

    try
    {
      await Task.Delay(RadiusDebounceMilliseconds, cancellation.Token).ConfigureAwait(true);
      await SearchEventsAsync().ConfigureAwait(true);
    }
    catch (OperationCanceledException)
    {
      // A newer radius change superseded this one before its search started; nothing to report.
    }
    finally
    {
      if (ReferenceEquals(_radiusCancellation, cancellation))
      {
        _radiusCancellation = null;
      }

      cancellation.Dispose();
    }
  }

  /// <summary>Applies a genre filter and searches immediately (chips are discrete, no debounce).</summary>
  public async Task SelectGenreAsync(GenreDto? genre)
  {
    SelectedGenre = genre;
    _radiusCancellation?.Cancel();
    await SearchEventsAsync().ConfigureAwait(true);
  }

  /// <summary>
  /// Selects an event, points the map at its pin and loads the venue's upcoming schedule. This never
  /// waits for a search to finish: a pin tap during a search still selects and loads the detail.
  /// </summary>
  public async Task SelectEventAsync(RadarEvent? radarEvent)
  {
    SelectedEvent = radarEvent;
    _map?.SelectPin(radarEvent?.Id);

    var cancellation = StartCancellation(ref _detailCancellation);

    try
    {
      if (radarEvent is null)
      {
        DetailSchedule = [];
        return;
      }

      var result = await _api
        .GetVenueScheduleAsync(new GetVenueScheduleQuery(radarEvent.VenueId, null, null), cancellation.Token)
        .ConfigureAwait(true);

      if (cancellation.IsCancellationRequested)
      {
        return;
      }

      if (!result.Success || result.Data is null)
      {
        Error = result.Message;
        DetailSchedule = [];
        return;
      }

      DetailSchedule = result.Data.Gigs;
    }
    catch (OperationCanceledException)
    {
      // A newer selection superseded this one; nothing to report.
    }
    catch (Exception exception)
    {
      Error = exception.Message;
    }
    finally
    {
      if (ReferenceEquals(_detailCancellation, cancellation))
      {
        _detailCancellation = null;
      }

      cancellation.Dispose();
    }
  }

  private async Task ResolveLocationCoreAsync()
  {
    var result = await _location.GetCurrentAsync().ConfigureAwait(true);

    if (result.Status == LocationStatus.Granted && result.Point is { } point)
    {
      Center = point;
      IsSampleLocation = false;
    }
    else
    {
      Center = RadarDefaults.Thonglor;
      IsSampleLocation = true;
    }

    _map?.SetCenter(Center.Latitude, Center.Longitude);
  }

  private async Task LoadGenresCoreAsync()
  {
    if (_genresLoaded)
    {
      return;
    }

    _genresLoaded = true;

    var result = await _api.GetGenresAsync().ConfigureAwait(true);

    if (!result.Success || result.Data is null)
    {
      Error = result.Message;
      return;
    }

    Genres.Clear();

    foreach (var genre in result.Data.Genres)
    {
      Genres.Add(genre);
    }
  }

  /// <summary>
  /// Last-wins search: cancels the previous search and always runs, so an action taken while another
  /// search is in flight is never dropped. Stale results are discarded and <see cref="BaseViewModel.IsBusy"/>
  /// is only cleared by the search that still owns the current cancellation source.
  /// </summary>
  private async Task SearchEventsAsync()
  {
    var cancellation = StartCancellation(ref _searchCancellation);
    IsBusy = true;
    Error = null;

    try
    {
      var genreIds = SelectedGenre is null ? null : new[] { SelectedGenre.Id };
      var query = new SearchRadarQuery(Center.Latitude, Center.Longitude, RadiusKm, genreIds);

      var result = await _api.SearchRadarAsync(query, cancellation.Token).ConfigureAwait(true);

      if (cancellation.IsCancellationRequested)
      {
        return;
      }

      if (!result.Success || result.Data is null)
      {
        Error = result.Message;
        return;
      }

      Events.Clear();

      foreach (var radarEvent in result.Data.Events)
      {
        Events.Add(radarEvent);
      }

      _map?.SetPins(BuildPins());

      // A search that lands after a pin tap must not clear that pin's selection.
      _map?.SelectPin(SelectedEvent?.Id);
    }
    catch (OperationCanceledException)
    {
      // A newer search superseded this one; nothing to report.
    }
    catch (Exception exception)
    {
      Error = exception.Message;
    }
    finally
    {
      if (ReferenceEquals(_searchCancellation, cancellation))
      {
        _searchCancellation = null;
        IsBusy = false;
      }

      cancellation.Dispose();
    }
  }

  private async Task LocateAsync()
  {
    IsBusy = true;

    try
    {
      await ResolveLocationCoreAsync().ConfigureAwait(true);
    }
    catch (Exception exception)
    {
      Error = exception.Message;
    }

    await SearchEventsAsync().ConfigureAwait(true);
  }

  private IReadOnlyList<MapPin> BuildPins() =>
    Events
      .Select(radarEvent => new MapPin(
        radarEvent.Id,
        radarEvent.Latitude,
        radarEvent.Longitude,
        radarEvent.ArtistImageUrl,
        radarEvent.ArtistName,
        radarEvent.VenueName))
      .ToArray();

  private async void OnPinSelected(object? sender, Guid eventId)
  {
    var radarEvent = Events.FirstOrDefault(item => item.Id == eventId);
    await SelectEventAsync(radarEvent).ConfigureAwait(true);
  }

  /// <summary>Installs a fresh cancellation source for <paramref name="field"/>, cancelling the previous one.</summary>
  private static CancellationTokenSource StartCancellation(ref CancellationTokenSource? field)
  {
    var cancellation = new CancellationTokenSource();
    var previous = field;
    field = cancellation;
    previous?.Cancel();
    return cancellation;
  }
}
