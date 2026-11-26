using CommunityToolkit.Mvvm.Input;

namespace Cozy.Mobile.Core.Radar;

using System.Collections.ObjectModel;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Mobile.Core.Api;
using Cozy.Contracts.Features.Promotions;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Map;
using Cozy.Mobile.Core.Mvvm;

/// <summary>
/// State and behaviour behind the radar screen: resolves the device location (falling back to the
/// Thonglor sample point), loads the genres once, searches venues and events for the current center/radius/genre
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
  private TaskCompletionSource? _searchFinished;
  private TaskCompletionSource? _radiusFinished;
  private sealed class VenuePreview
  {
    public IReadOnlyList<ScheduleGig>? Schedule { get; set; }
    public string? Cover { get; set; }
    public DateTimeOffset ScheduleRead { get; set; }
    public DateTimeOffset CoverRead { get; set; }
  }

  private readonly Dictionary<Guid, VenuePreview> _detailCache = [];
  private DateTimeOffset? _nextArtistChangeAtUtc;
  private readonly HashSet<Guid> _seenDeals = [];
  public Guid SessionId { get; } = Guid.NewGuid();
  public IReadOnlyDictionary<Guid, RadarOfferVenue> OfferVenues { get; private set; } =
    new Dictionary<Guid, RadarOfferVenue>();
  private bool _hasAppeared;
  private bool _genresLoaded;
  private GeoPoint _center = RadarDefaults.Thonglor;
  private double _radiusKm = RadarDefaults.DefaultRadiusKm;
  private bool _isSampleLocation = true;
  private GenreDto? _selectedGenre;
  private IReadOnlyList<RadarVenue> _nearbyVenues = [];
  private RadarVenue? _selectedVenue;
  private RadarEvent? _selectedEvent;
  private IReadOnlyList<ScheduleGig> _detailSchedule = [];
  private bool _isDetailLoading;
  private string? _detailError;
  private string? _detailCoverImageUrl;

  public RadarViewModel(ICozyApi api, ILocationProvider location)
  {
    _api = api;
    _location = location;

    RefreshCommand = new AsyncRelayCommand(SearchEventsAsync);
    LocateCommand = new AsyncRelayCommand(LocateAsync);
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

  public IReadOnlyList<RadarVenue> NearbyVenues
  {
    get => _nearbyVenues;
    private set => SetProperty(ref _nearbyVenues, value);
  }

  public Guid? ResultGenreId { get; private set; }

  public RadarVenue? SelectedVenue
  {
    get => _selectedVenue;
    private set => SetProperty(ref _selectedVenue, value);
  }

  public bool IsDetailLoading
  {
    get => _isDetailLoading;
    private set => SetProperty(ref _isDetailLoading, value);
  }

  public string? DetailError
  {
    get => _detailError;
    private set => SetProperty(ref _detailError, value);
  }

  /// <summary>Upcoming gigs at the selected venue, including gigs outside the radar event window.</summary>
  public IReadOnlyList<ScheduleGig> DetailSchedule
  {
    get => _detailSchedule;
    private set => SetProperty(ref _detailSchedule, value);
  }

  public Guid? DetailScheduleVenueId { get; private set; }

  public string? DetailCoverImageUrl
  {
    get => _detailCoverImageUrl;
    private set => SetProperty(ref _detailCoverImageUrl, value);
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

  public AsyncRelayCommand RefreshCommand { get; }

  public AsyncRelayCommand LocateCommand { get; }

  public DateTimeOffset? NextArtistChangeAtUtc
  {
    get => _nextArtistChangeAtUtc;
    private set => SetProperty(ref _nextArtistChangeAtUtc, value);
  }

  public void ApplyArtistDeadline()
  {
    NextArtistChangeAtUtc = null;
    _map?.SetPins(BuildPins());
  }

  public void CancelVisibleRequests()
  {
    _radiusCancellation?.Cancel();
    _searchCancellation?.Cancel();
    _detailCancellation?.Cancel();
  }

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
    map.SelectPin(SelectedVenue?.VenueId);
  }

  /// <summary>Search as soon as the location is ready while loading filter choices independently.</summary>
  public override Task OnAppearingAsync() => InitializeAsync(default);

  private async Task InitializeAsync(CancellationToken token)
  {
    if (_hasAppeared)
    {
      return;
    }

    IsBusy = true;
    await Task.WhenAll(LoadInitialVenuesAsync(token), LoadGenresCoreAsync(token));
  }

  private async Task LoadInitialVenuesAsync(CancellationToken token)
  {
    try
    {
      await ResolveLocationCoreAsync(token, allowRecent: true).ConfigureAwait(true);
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
    catch (Exception exception)
    {
      Error = exception.Message;
    }

    if (!token.IsCancellationRequested)
    {
      _hasAppeared = true;
      await SearchEventsAsync(false, token).ConfigureAwait(true);
    }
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
    var finished = _radiusFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    _searchCancellation?.Cancel();

    try
    {
      await Task.Delay(RadiusDebounceMilliseconds, cancellation.Token).ConfigureAwait(true);
      await SearchEventsAsync(false, cancellation.Token).ConfigureAwait(true);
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
        _radiusFinished = null;
      }

      finished.TrySetResult();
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
  public Task SelectEventAsync(RadarEvent? radarEvent)
  {
    var venue = radarEvent is null ? null :
      NearbyVenues.FirstOrDefault(item => item.VenueId == radarEvent.VenueId) ?? VenueFromEvent(radarEvent);
    return SelectDetailAsync(venue, radarEvent);
  }

  public Task SelectVenueAsync(RadarVenue? venue) =>
    SelectDetailAsync(venue, Events.FirstOrDefault(item => item.VenueId == venue?.VenueId));

  private Task SelectDetailAsync(RadarVenue? venue, RadarEvent? radarEvent)
  {
    _detailCache.TryGetValue(venue?.VenueId ?? Guid.Empty, out var cached);
    if (SelectedVenue?.VenueId != venue?.VenueId)
    {
      _detailCancellation?.Cancel();
      DetailScheduleVenueId = venue?.VenueId;
      DetailSchedule = cached?.Schedule ?? [];
      DetailCoverImageUrl = cached?.Cover;
      DetailError = null;
      IsDetailLoading = venue is not null && cached?.Schedule is null;
    }

    SelectedEvent = radarEvent;
    SelectedVenue = venue;
    _map?.SelectPin(venue?.VenueId);
    return venue is null ? Task.CompletedTask : LoadPreviewAsync(venue);
  }

  private async Task LoadPreviewAsync(RadarVenue venue, CancellationToken token = default, bool refresh = false)
  {
    var venueId = venue.VenueId;
    if (!_detailCache.TryGetValue(venueId, out var cached))
    {
      if (_detailCache.Count >= 32)
      {
        _detailCache.Remove(_detailCache.MinBy(pair => pair.Value.ScheduleRead).Key);
      }
      _detailCache[venueId] = cached = new VenuePreview();
    }
    var oldest = DateTimeOffset.UtcNow.AddMinutes(-1);
    var readSchedule = refresh || cached.ScheduleRead < oldest;
    var readCover = refresh || cached.CoverRead < oldest;
    if (!readSchedule && !readCover)
    {
      return;
    }
    var cancellation = StartCancellation(ref _detailCancellation, token);
    try
    {
      await Task.WhenAll(
        readSchedule ? LoadScheduleAsync(venue, cached, cancellation.Token) : Task.CompletedTask,
        readCover ? LoadCoverAsync(venueId, cached, cancellation.Token) : Task.CompletedTask);
    }
    finally
    {
      if (ReferenceEquals(_detailCancellation, cancellation))
      {
        _detailCancellation = null;
        IsDetailLoading = false;
      }
      cancellation.Dispose();
    }
  }

  private async Task LoadCoverAsync(Guid venueId, VenuePreview cached, CancellationToken token)
  {
    try
    {
      var profile = await _api.GetVenueAsync(new(venueId), token);
      if (!token.IsCancellationRequested && profile.Success && profile.Data is { } venue && venue.Id == venueId)
      {
        DetailCoverImageUrl = cached.Cover = venue.CoverImageUrl;
        cached.CoverRead = DateTimeOffset.UtcNow;
      }
    }
    catch (OperationCanceledException) { }
    catch (Exception exception)
    {
      System.Diagnostics.Debug.WriteLine($"Radar venue cover unavailable: {exception.GetType().Name}");
    }
  }

  private async Task LoadScheduleAsync(RadarVenue venue, VenuePreview cached, CancellationToken token)
  {
    try
    {
      // An explicit service night includes sets that have already finished earlier tonight.
      DateOnly? from = TimeZoneInfo.TryFindSystemTimeZoneById(venue.TimeZoneId, out var zone)
        ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime.AddHours(-4)) : null;
      var result = await _api
        .GetVenueScheduleAsync(new GetVenueScheduleQuery(venue.VenueId, from, null), token)
        .ConfigureAwait(true);

      if (token.IsCancellationRequested)
      {
        return;
      }

      if (!result.Success || result.Data is null)
      {
        DetailError = result.UserMessage;
        return;
      }

      DetailError = null;
      var gigs = result.Data.Gigs;
      if (gigs.Count != DetailSchedule.Count || gigs.Where((gig, index) => !SameGig(gig, DetailSchedule[index])).Any())
      {
        DetailSchedule = gigs;
      }
      cached.Schedule = DetailSchedule;
      cached.ScheduleRead = DateTimeOffset.UtcNow;
    }
    catch (OperationCanceledException)
    {
      // A newer selection superseded this one; nothing to report.
    }
    catch (Exception exception)
    {
      if (!token.IsCancellationRequested)
      {
        DetailError = exception.Message;
      }
    }
    finally
    {
      if (!token.IsCancellationRequested)
      {
        IsDetailLoading = false;
      }
    }
  }

  private async Task ResolveLocationCoreAsync(CancellationToken token = default, bool allowRecent = false)
  {
    var result = allowRecent
      ? await _location.GetRecentOrCurrentAsync(token).ConfigureAwait(true)
      : await _location.GetCurrentAsync(token).ConfigureAwait(true);
    token.ThrowIfCancellationRequested();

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

  private async Task LoadGenresCoreAsync(CancellationToken token)
  {
    if (_genresLoaded)
    {
      return;
    }

    var result = await _api.GetGenresAsync(token).ConfigureAwait(true);
    token.ThrowIfCancellationRequested();

    if (!result.Success || result.Data is null)
    {
      return;
    }

    _genresLoaded = true;
    Genres.Clear();

    foreach (var genre in result.Data.Genres)
    {
      Genres.Add(genre);
    }
    OnPropertyChanged(nameof(Genres));
  }

  /// <summary>
  /// Last-wins search: cancels the previous search and always runs, so an action taken while another
  /// search is in flight is never dropped. Stale results are discarded and <see cref="BaseViewModel.IsBusy"/>
  /// is only cleared by the search that still owns the current cancellation source.
  /// </summary>
  public Task RefreshVisibleAsync() => RefreshSnapshotAsync(null, default);

  public async Task RefreshSnapshotAsync(IReadOnlySet<Guid>? changed, CancellationToken token)
  {
    foreach (var id in _detailCache.Keys.Where(id => changed is null || changed.Contains(id)).ToArray())
    {
      _detailCache[id].ScheduleRead = DateTimeOffset.MinValue;
      _detailCache[id].CoverRead = DateTimeOffset.MinValue;
    }

    // An invalidation arriving during a filter change still needs a snapshot after that search.
    while ((_radiusFinished ?? _searchFinished) is { } pending)
    {
      await pending.Task.WaitAsync(token);
    }
    token.ThrowIfCancellationRequested();
    if (!_hasAppeared)
    {
      await InitializeAsync(token);
      return;
    }

    var detail = SelectedVenue is { } selected && (changed is null || changed.Contains(selected.VenueId))
      ? LoadPreviewAsync(selected, token, refresh: true) : Task.CompletedTask;
    await Task.WhenAll(detail, SearchEventsAsync(true, token), LoadGenresCoreAsync(token));
  }

  private Task SearchEventsAsync() => SearchEventsAsync(false);

  private async Task SearchEventsAsync(bool background, CancellationToken token = default)
  {
    var cancellation = StartCancellation(ref _searchCancellation, token);
    var finished = _searchFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    if (!background)
    {
      IsBusy = true;
    }

    if (!background)
    {
      Error = null;
    }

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
        Error = result.UserMessage;
        return;
      }

      // Offer groups can include venues outside the active genre filter.
      Error = null;
      var artistDeadlineChanged = NextArtistChangeAtUtc != result.Data.NextArtistChangeAtUtc;
      NextArtistChangeAtUtc = result.Data.NextArtistChangeAtUtc;
      var nearbyIds = result.Data.NearbyVenues?.Select(venue => venue.VenueId).ToHashSet();
      OfferVenues = (result.Data.Venues ?? [])
        .Where(venue => venue.Offers.Count > 0 && (nearbyIds is null || nearbyIds.Contains(venue.VenueId)))
        .ToDictionary(venue => venue.VenueId);
      var entries = result.Data.Events.Select(item => OfferVenues.TryGetValue(item.VenueId, out var venue)
        ? item with { ArtistName = $"{item.ArtistName} · {DealLabel(venue)}" }
        : item).ToList();
      var eventVenues = entries.Select(item => item.VenueId).ToHashSet();
      foreach (var venue in OfferVenues.Values.Where(v => !eventVenues.Contains(v.VenueId)))
      {
        var offer = venue.Offers.OrderBy(o => o.EndsAt).First();
        entries.Add(new RadarEvent(venue.VenueId, Guid.Empty, $"{DealLabel(venue)} · {offer.Name}", null,
          venue.VenueId, venue.VenueName, null, venue.Latitude, venue.Longitude, offer.EndsAt.LocalDateTime,
          offer.Tables.Select(t => (decimal?)t.Price).Min() ?? offer.TicketPrice, "THB", venue.DistanceKm, []));
      }

      var venues = result.Data.NearbyVenues ?? entries.Select(VenueFromEvent)
        .DistinctBy(venue => venue.VenueId).OrderBy(venue => venue.DistanceKm).ToArray();
      var venuesChanged = !venues.SequenceEqual(NearbyVenues);
      var eventsChanged = entries.Count != Events.Count || entries.Where((item, index) =>
        !SameEvent(item, Events[index])).Any();
      if (eventsChanged)
      {
        Events.Clear();
        foreach (var entry in entries)
        {
          Events.Add(entry);
        }
      }

      ResultGenreId = genreIds?.FirstOrDefault();
      if (venuesChanged)
      {
        NearbyVenues = venues;
      }

      if (eventsChanged || venuesChanged || artistDeadlineChanged)
      {
        _map?.SetPins(BuildPins());
      }

      if (SelectedVenue is { } selected)
      {
        var refreshed = NearbyVenues.FirstOrDefault(item => item.VenueId == selected.VenueId);
        if (refreshed is null)
        {
          await SelectVenueAsync(null);
        }
        else
        {
          if (eventsChanged || venuesChanged)
          {
            SelectedEvent = Events.FirstOrDefault(item => item.Id == SelectedEvent?.Id)
              ?? Events.FirstOrDefault(item => item.VenueId == refreshed.VenueId);
            SelectedVenue = refreshed;
          }

        }
      }
      cancellation.Token.ThrowIfCancellationRequested();
      foreach (var offer in OfferVenues.Values.SelectMany(v => v.Offers))
      {
        if (!_seenDeals.Add(offer.Id))
        {
          continue;
        }

        try
        {
          var recorded = await _api.RecordEngagementAsync(offer.Id, new(EngagementKind.Impression, Guid.NewGuid(), SessionId), cancellation.Token);
          if (!recorded.Success)
          {
            _seenDeals.Remove(offer.Id);
          }
        }
        catch (HttpRequestException) { _seenDeals.Remove(offer.Id); }
        catch (OperationCanceledException) { _seenDeals.Remove(offer.Id); throw; }
      }

      // A search that lands after a pin tap must not clear that pin's selection.
      if (eventsChanged || venuesChanged)
      {
        _map?.SelectPin(SelectedVenue?.VenueId);
      }
    }
    catch (OperationCanceledException)
    {
      // A newer search superseded this one; nothing to report.
    }
    catch (Exception exception)
    {
      if (!cancellation.IsCancellationRequested)
      {
        Error = exception.Message;
      }
    }
    finally
    {
      if (ReferenceEquals(_searchCancellation, cancellation))
      {
        _searchCancellation = null;
        _searchFinished = null;
        IsBusy = false;
      }

      finished.TrySetResult();
      cancellation.Dispose();
    }
  }

  private static bool SameEvent(RadarEvent left, RadarEvent right) =>
    left with { GenreIds = right.GenreIds } == right && left.GenreIds.SequenceEqual(right.GenreIds);

  private static bool SameGig(ScheduleGig left, ScheduleGig right) =>
    left with { Artists = right.Artists, GenreIds = right.GenreIds } == right
      && left.Artists.SequenceEqual(right.Artists)
      && (left.GenreIds ?? []).SequenceEqual(right.GenreIds ?? []);

  private static RadarVenue VenueFromEvent(RadarEvent item) =>
    new(item.VenueId, item.VenueName, item.Latitude, item.Longitude, item.DistanceKm, string.Empty, item.VenueArea);

  public bool HasFlashDeal(Guid venueId) => OfferVenues.TryGetValue(venueId, out var venue) && venue.Offers.Any(o => o.IsFlash);

  private static string DealLabel(RadarOfferVenue venue)
  {
    var offer = venue.Offers.OrderByDescending(o => o.IsFlash).ThenBy(o => o.EndsAt).First();
    return $"{(offer.IsFlash ? "⚡ Flash Deal" : "โปรโมชั่น")} ถึง {offer.EndsAt.ToLocalTime():HH:mm}";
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

  private IReadOnlyList<MapPin> BuildPins()
  {
    var now = DateTimeOffset.UtcNow;
    return NearbyVenues.Select(venue =>
    {
      var artist = venue.FeaturedArtist?.EndsAtUtc > now ? venue.FeaturedArtist : null;
      return new MapPin(venue.VenueId, venue.Latitude, venue.Longitude, artist?.ArtistImageUrl,
        venue.VenueName, artist?.ArtistName ?? venue.AddressLine, HasFlashDeal(venue.VenueId),
        artist is not null, artist?.StartsAtUtc <= now);
    }).ToArray();
  }

  private async void OnPinSelected(object? sender, Guid venueId)
  {
    var venue = NearbyVenues.FirstOrDefault(item => item.VenueId == venueId);
    await SelectVenueAsync(venue).ConfigureAwait(true);
  }

  /// <summary>Installs a fresh cancellation source for <paramref name="field"/>, cancelling the previous one.</summary>
  private static CancellationTokenSource StartCancellation(ref CancellationTokenSource? field, CancellationToken token = default)
  {
    var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
    var previous = field;
    field = cancellation;
    previous?.Cancel();
    return cancellation;
  }
}
