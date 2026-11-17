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
public sealed class RadarViewModel : BaseViewModel
{
  /// <summary>Radius changes are coalesced for this long before the API is asked again.</summary>
  private const int RadiusDebounceMilliseconds = 400;

  private readonly ICozyApi _api;
  private readonly ILocationProvider _location;

  private IMapSurface? _map;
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

    RefreshCommand = new AsyncCommand(RefreshAsync);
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
  public override Task OnAppearingAsync()
  {
    if (_hasAppeared)
    {
      return Task.CompletedTask;
    }

    _hasAppeared = true;

    return RunAsync(async () =>
    {
      await ResolveLocationCoreAsync().ConfigureAwait(true);
      await LoadGenresCoreAsync().ConfigureAwait(true);
      await LoadEventsCoreAsync(CancellationToken.None).ConfigureAwait(true);
    });
  }

  /// <summary>
  /// Clamps the radius to the slider range, debounces the search by
  /// <see cref="RadiusDebounceMilliseconds"/> and cancels the pending delay/request as soon as a
  /// newer radius arrives, so dragging the slider fires one search.
  /// </summary>
  public async Task SetRadiusAsync(double radiusKm)
  {
    RadiusKm = Math.Clamp(radiusKm, RadarDefaults.MinRadiusKm, RadarDefaults.MaxRadiusKm);
    _map?.SetRadius(RadiusKm);

    _radiusCancellation?.Cancel();

    var cancellation = new CancellationTokenSource();
    _radiusCancellation = cancellation;

    try
    {
      await Task.Delay(RadiusDebounceMilliseconds, cancellation.Token).ConfigureAwait(true);
      await LoadEventsAsync(cancellation.Token).ConfigureAwait(true);
    }
    catch (OperationCanceledException)
    {
      // A newer radius change superseded this one; nothing to report to the user.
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
    await LoadEventsAsync().ConfigureAwait(true);
  }

  /// <summary>Selects an event, points the map at its pin and loads the venue's upcoming schedule.</summary>
  public Task SelectEventAsync(RadarEvent? radarEvent) => RunAsync(async () =>
  {
    SelectedEvent = radarEvent;
    _map?.SelectPin(radarEvent?.Id);

    if (radarEvent is null)
    {
      DetailSchedule = [];
      return;
    }

    var result = await _api
      .GetVenueScheduleAsync(new GetVenueScheduleQuery(radarEvent.VenueId, null, null))
      .ConfigureAwait(true);

    if (!result.Success || result.Data is null)
    {
      Error = result.Message;
      DetailSchedule = [];
      return;
    }

    DetailSchedule = result.Data.Gigs;
  });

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

  private Task LoadEventsAsync(CancellationToken cancellationToken = default) =>
    RunAsync(async () =>
    {
      try
      {
        await LoadEventsCoreAsync(cancellationToken).ConfigureAwait(true);
      }
      catch (OperationCanceledException)
      {
        // Superseded by a newer search: not a user-facing failure.
      }
    });

  private async Task LoadEventsCoreAsync(CancellationToken cancellationToken)
  {
    var genreIds = SelectedGenre is null ? null : new[] { SelectedGenre.Id };
    var query = new SearchRadarQuery(Center.Latitude, Center.Longitude, RadiusKm, genreIds);

    var result = await _api.SearchRadarAsync(query, cancellationToken).ConfigureAwait(true);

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
  }

  private Task RefreshAsync() => LoadEventsAsync();

  private Task LocateAsync() => RunAsync(async () =>
  {
    await ResolveLocationCoreAsync().ConfigureAwait(true);
    await LoadEventsCoreAsync(CancellationToken.None).ConfigureAwait(true);
  });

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
}
