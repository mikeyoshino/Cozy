namespace Cozy.Mobile.Tests;

using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Contracts.Features.Venues.GetVenue;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Radar;
using Cozy.Mobile.Tests.Fakes;
using Xunit;

public sealed class RadarViewModelTests
{
  private static readonly GeoPoint DevicePoint = new(13.7500, 100.5900);

  [Fact]
  public async Task First_visit_displays_venues_while_genre_choices_are_loading()
  {
    var venueId = Guid.NewGuid();
    var genre = new GenreDto(Guid.NewGuid(), "indie", "Indie");
    var api = new FakeCozyApi
    {
      GenreGate = new(TaskCreationOptions.RunContinuationsAsynchronously),
      GenresResult = ApiResult<GetGenresResponse>.Ok(new([genre])),
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([CreateRadarEvent(venueId)])),
    };
    var vm = CreateViewModel(api);
    var firstVisit = vm.OnAppearingAsync();
    try
    {
      Assert.Equal(venueId, Assert.Single(vm.NearbyVenues).VenueId);
      Assert.False(vm.IsBusy);
      Assert.Empty(vm.Genres);
    }
    finally
    {
      api.GenreGate.SetResult(true);
      await firstVisit;
    }
    Assert.Equal(genre, Assert.Single(vm.Genres));
    Assert.Single(api.SearchRadarQueries);
  }

  [Fact]
  public async Task Locate_after_a_recent_fix_searches_again_at_the_new_device_position()
  {
    var previous = new GeoPoint(13.748, 100.587);
    var location = new FakeLocationProvider(new(LocationStatus.Granted, DevicePoint))
    {
      Recent = new(LocationStatus.Granted, previous),
    };
    var api = new FakeCozyApi();
    var vm = CreateViewModel(api, location);

    await vm.OnAppearingAsync();
    Assert.Equal(previous, vm.Center);
    Assert.Equal(0, location.Calls);

    vm.LocateCommand.Execute(null);
    Assert.Equal(1, location.Calls);
    Assert.Equal(DevicePoint, vm.Center);
    Assert.Equal(DevicePoint, new GeoPoint(api.SearchRadarQueries[1].Latitude, api.SearchRadarQueries[1].Longitude));
  }

  [Fact]
  public async Task Denied_location_falls_back_to_thonglor()
  {
    var location = new FakeLocationProvider(new LocationResult(LocationStatus.Denied, null));
    var viewModel = CreateViewModel(location: location);

    await viewModel.OnAppearingAsync();

    Assert.Equal(RadarDefaults.Thonglor, viewModel.Center);
    Assert.True(viewModel.IsSampleLocation);
  }

  [Fact]
  public async Task Genre_selection_is_sent_to_the_api()
  {
    var api = new FakeCozyApi();
    var viewModel = CreateViewModel(api: api);
    var genre = new GenreDto(Guid.Parse("00000000-0000-0000-0000-000000000042"), "indie", "Indie");

    await viewModel.SelectGenreAsync(genre);

    var query = Assert.Single(api.SearchRadarQueries);
    var genreIds = query.GenreIds;
    Assert.NotNull(genreIds);
    Assert.Equal(genre.Id, Assert.Single(genreIds!));
  }

  [Fact]
  public async Task Rapid_radius_changes_trigger_one_request()
  {
    var api = new FakeCozyApi();
    var location = new FakeLocationProvider(new LocationResult(LocationStatus.Granted, DevicePoint));
    var viewModel = CreateViewModel(api, location);
    await viewModel.OnAppearingAsync();
    var initialRequests = api.SearchRadarQueries.Count;

    var supersededByMiddle = viewModel.SetRadiusAsync(2);
    var supersededByLast = viewModel.SetRadiusAsync(3);
    await viewModel.SetRadiusAsync(31);
    await Task.WhenAll(supersededByMiddle, supersededByLast);

    var query = Assert.Single(api.SearchRadarQueries.Skip(initialRequests));
    Assert.Equal(30d, query.RadiusKm);
    Assert.Equal(DevicePoint, new GeoPoint(query.Latitude, query.Longitude));
    Assert.Equal(1, location.Calls);
  }

  [Fact]
  public async Task Changing_radius_discards_in_flight_results_during_debounce()
  {
    var staleVenue = Guid.NewGuid();
    var currentVenue = Guid.NewGuid();
    var genre = new GenreDto(Guid.NewGuid(), "jazz", "Jazz");
    var api = new FakeCozyApi
    {
      SearchRadarHandler = query => ApiResult<SearchRadarResponse>.Ok(
        new([CreateRadarEvent(query.RadiusKm == 16 ? currentVenue : staleVenue)])),
    };
    var gate = HoldSearches(api);
    var vm = CreateViewModel(api);
    var publishedVenues = new List<Guid>();
    vm.PropertyChanged += (_, change) =>
    {
      if (change.PropertyName == nameof(vm.NearbyVenues))
      {
        publishedVenues.AddRange(vm.NearbyVenues.Select(v => v.VenueId));
      }
    };
    var oldSearch = vm.SelectGenreAsync(genre);
    var latestSearch = vm.SetRadiusAsync(16);
    gate.SetResult(true);
    await oldSearch;
    await latestSearch;

    Assert.DoesNotContain(staleVenue, publishedVenues);
    Assert.Equal(currentVenue, Assert.Single(vm.NearbyVenues).VenueId);
    Assert.Equal(genre.Id, vm.ResultGenreId);
  }

  [Fact]
  public async Task Api_error_sets_error_and_keeps_events_empty()
  {
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Fail(500, "boom"),
    };
    var viewModel = CreateViewModel(api: api);

    await viewModel.OnAppearingAsync();

    Assert.True(viewModel.HasError);
    Assert.Equal("ไม่สามารถดำเนินการได้ กรุณาลองอีกครั้ง", viewModel.Error);
    Assert.Empty(viewModel.Events);
  }

  [Fact]
  public async Task Genre_selected_while_a_search_is_in_flight_is_not_dropped()
  {
    var api = new FakeCozyApi();
    var gate = HoldSearches(api);
    var viewModel = CreateViewModel(api: api);
    var genre = new GenreDto(Guid.Parse("00000000-0000-0000-0000-000000000042"), "indie", "Indie");

    var heldSearch = viewModel.OnAppearingAsync();
    Assert.Single(api.SearchRadarQueries);

    var genreSearch = viewModel.SelectGenreAsync(genre);

    gate.SetResult(true);
    await Task.WhenAll(heldSearch, genreSearch);

    var queries = api.SearchRadarQueries;
    Assert.Equal(2, queries.Count);
    var genreIds = queries[1].GenreIds;
    Assert.NotNull(genreIds);
    Assert.Equal(genre.Id, Assert.Single(genreIds!));
  }

  [Fact]
  public async Task Pin_selection_works_while_a_search_is_in_flight()
  {
    var api = new FakeCozyApi();
    var gate = HoldSearches(api);
    var viewModel = CreateViewModel(api: api);
    var venueId = Guid.NewGuid();
    var radarEvent = CreateRadarEvent(venueId);

    var heldSearch = viewModel.OnAppearingAsync();
    Assert.Single(api.SearchRadarQueries);

    try
    {
      await viewModel.SelectEventAsync(radarEvent);

      Assert.Same(radarEvent, viewModel.SelectedEvent);
      Assert.Equal(venueId, Assert.Single(api.ScheduleQueries).VenueId);
    }
    finally
    {
      gate.SetResult(true);
      await heldSearch;
    }
  }

  [Fact]
  public async Task A_venue_pin_uses_its_featured_portrait_when_the_event_page_is_empty()
  {
    const string portrait = "https://example.test/singer.png";
    var now = DateTimeOffset.UtcNow;
    var artist = new RadarFeaturedArtist(Guid.NewGuid(), "Singer", portrait, now.AddMinutes(-10), now.AddMinutes(30));
    var venue = new RadarVenue(Guid.NewGuid(), "Room", 13.73, 100.58, 0.2, "15 Main Street", FeaturedArtist: artist);
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([], NearbyVenues: [venue])),
    };
    var viewModel = CreateViewModel(api);
    var map = new FakeMapSurface();
    viewModel.AttachMap(map);
    await viewModel.OnAppearingAsync();
    var pin = Assert.Single(map.Pins);
    Assert.Equal(portrait, pin.ImageUrl);
    Assert.Equal("Singer", pin.Subtitle);
    Assert.True(pin.IsPerforming);
  }

  [Fact]
  public async Task An_upcoming_artist_without_a_portrait_uses_the_artist_marker_until_the_set_ends()
  {
    var now = DateTimeOffset.UtcNow;
    var artist = new RadarFeaturedArtist(Guid.NewGuid(), "Singer", null, now.AddHours(1), now.AddHours(2));
    var venue = new RadarVenue(Guid.NewGuid(), "Room", 13.73, 100.58, 0.2, "Street", FeaturedArtist: artist);
    var poster = CreateRadarEvent(venue.VenueId) with { ArtistImageUrl = "https://example.test/poster.jpg" };
    var expired = venue with
    {
      VenueId = Guid.NewGuid(),
      FeaturedArtist = artist with
      { StartsAtUtc = now.AddHours(-2), EndsAtUtc = now.AddHours(-1) }
    };
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([poster], NearbyVenues: [venue, expired])),
    };
    var viewModel = CreateViewModel(api);
    var map = new FakeMapSurface();
    viewModel.AttachMap(map);
    await viewModel.OnAppearingAsync();
    var upcoming = Assert.Single(map.Pins, p => p.VenueId == venue.VenueId);
    Assert.True(upcoming.HasArtist);
    Assert.False(upcoming.IsPerforming);
    Assert.Null(upcoming.ImageUrl);
    var store = Assert.Single(map.Pins, p => p.VenueId == expired.VenueId);
    Assert.False(store.HasArtist);
    Assert.Equal(expired.AddressLine, store.Subtitle);
  }

  [Fact]
  public async Task Multiple_events_at_one_venue_share_one_map_pin()
  {
    var venueId = Guid.NewGuid();
    var first = CreateRadarEvent(venueId);
    var second = CreateRadarEvent(venueId);
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([first, second])),
    };
    var viewModel = CreateViewModel(api);
    var map = new FakeMapSurface();
    viewModel.AttachMap(map);

    await viewModel.OnAppearingAsync();
    await viewModel.SelectEventAsync(second);

    Assert.Single(map.Pins);
    Assert.Equal(venueId, map.SelectedPin);
    Assert.Equal(2, viewModel.Events.Count);
    Assert.Equal(second.Id, viewModel.SelectedEvent?.Id);
  }

  [Fact]
  public async Task Venue_without_a_gig_or_offer_can_be_selected_and_disappears_when_outside_the_search()
  {
    var venue = new RadarVenue(Guid.NewGuid(), "Neighborhood club", 13.7302, 100.5827, 0.8, "15 Main Street");
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([], NearbyVenues: [venue])),
    };
    var viewModel = CreateViewModel(api);
    var map = new FakeMapSurface();
    viewModel.AttachMap(map);

    await viewModel.OnAppearingAsync();

    Assert.Empty(viewModel.Events);
    Assert.Equal(venue, Assert.Single(viewModel.NearbyVenues));
    var pin = Assert.Single(map.Pins);
    Assert.Equal(venue.VenueName, pin.Title);
    Assert.Equal(venue.Latitude, pin.Latitude);
    Assert.Equal(venue.Longitude, pin.Longitude);
    map.RaisePinSelected(venue.VenueId);
    Assert.Equal(venue, viewModel.SelectedVenue);
    Assert.Null(viewModel.SelectedEvent);
    Assert.Equal(venue.VenueId, map.SelectedPin);
    Assert.Equal(venue.VenueId, Assert.Single(api.ScheduleQueries).VenueId);

    await viewModel.RefreshVisibleAsync();
    Assert.Equal(venue, viewModel.SelectedVenue);
    api.SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([], NearbyVenues: []));
    await viewModel.SetRadiusAsync(0.5);

    Assert.Empty(map.Pins);
    Assert.Null(map.SelectedPin);
    Assert.Null(viewModel.SelectedVenue);
    Assert.Empty(viewModel.DetailSchedule);
  }

  [Fact]
  public async Task Venue_selection_survives_event_removal_and_schedule_retry()
  {
    var venue = new RadarVenue(Guid.NewGuid(), "Club", 13.74, 100.58, 1.2, "32 Main Street");
    var entry = CreateRadarEvent(venue.VenueId);
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([entry], NearbyVenues: [venue])),
      ScheduleResult = ApiResult<GetVenueScheduleResponse>.Fail(500, "unavailable"),
    };
    var viewModel = CreateViewModel(api);
    await viewModel.OnAppearingAsync();
    await viewModel.SelectVenueAsync(venue);
    Assert.NotNull(viewModel.DetailError);
    Assert.Equal(entry.Id, viewModel.SelectedEvent?.Id);

    var futureGig = new ScheduleGig(Guid.NewGuid(), new(2026, 12, 1), new(19, 0), new(20, 0),
      false, "Next week's show", []);
    api.ScheduleResult = ApiResult<GetVenueScheduleResponse>.Ok(new(venue.VenueId, venue.VenueName, [futureGig]));
    api.SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([], NearbyVenues: [venue]));
    await viewModel.RefreshVisibleAsync();

    Assert.Equal(venue, viewModel.SelectedVenue);
    Assert.Null(viewModel.SelectedEvent);
    Assert.Null(viewModel.DetailError);
    Assert.Equal(futureGig.Id, Assert.Single(viewModel.DetailSchedule).Id);
  }

  [Fact]
  public async Task Equivalent_schedules_retain_rows_and_reopening_a_cached_venue_needs_no_new_request()
  {
    var venue = new RadarVenue(Guid.NewGuid(), "Club", 13.74, 100.58, 1.2, "32 Main Street");
    var artist = new ScheduleArtist(Guid.NewGuid(), "Headliner");
    var gig = new ScheduleGig(Guid.NewGuid(), new(2026, 12, 1), new(19, 0), new(20, 0),
      false, "Show", [artist], GenreIds: [Guid.NewGuid()]);
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([], NearbyVenues: [venue])),
      ScheduleResult = ApiResult<GetVenueScheduleResponse>.Ok(new(venue.VenueId, "Club", [gig])),
    };
    var vm = CreateViewModel(api);
    await vm.OnAppearingAsync();
    await vm.SelectVenueAsync(venue);
    var first = vm.DetailSchedule;
    var notifications = new List<string?>();
    vm.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);

    api.ScheduleResult = ApiResult<GetVenueScheduleResponse>.Ok(new(venue.VenueId, "Club",
      [gig with { Artists = [artist with { }], GenreIds = [.. gig.GenreIds!] }]));
    await vm.RefreshVisibleAsync();

    Assert.Same(first, vm.DetailSchedule);
    Assert.DoesNotContain(nameof(vm.IsDetailLoading), notifications);
    Assert.DoesNotContain(nameof(vm.DetailSchedule), notifications);
    await vm.SelectVenueAsync(null);
    await vm.SelectVenueAsync(venue);
    Assert.Same(first, vm.DetailSchedule);
    Assert.Equal(2, api.ScheduleQueries.Count);
  }

  [Fact]
  public async Task Changes_at_another_venue_leave_open_schedule_alone_and_invalidate_its_own_cache()
  {
    var first = new RadarVenue(Guid.NewGuid(), "Club A", 13.74, 100.58, 1.2, "32 Main Street");
    var second = first with { VenueId = Guid.NewGuid(), VenueName = "Club B" };
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([], NearbyVenues: [first, second])),
    };
    var vm = CreateViewModel(api);
    await vm.OnAppearingAsync();
    await vm.SelectVenueAsync(first);
    await vm.SelectVenueAsync(second);
    await vm.RefreshSnapshotAsync(new HashSet<Guid> { first.VenueId }, TestContext.Current.CancellationToken);
    Assert.Equal(second, vm.SelectedVenue);
    Assert.Equal(2, api.ScheduleQueries.Count);
    await vm.SelectVenueAsync(first);
    Assert.Equal(3, api.ScheduleQueries.Count);
    Assert.Equal(first.VenueId, api.ScheduleQueries[^1].VenueId);
  }

  [Fact]
  public async Task Venue_cover_refreshes_independently_of_the_schedule_and_its_errors()
  {
    var venue = new RadarVenue(Guid.NewGuid(), "Club", 13.74, 100.58, 1.2, "Main Street");
    var profile = new GetVenueResponse(venue.VenueId, venue.VenueName, "", 0, 0, [], CoverImageUrl: "https://images.test/venue.jpg");
    var scheduleGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([], NearbyVenues: [venue])),
      ScheduleGate = scheduleGate,
      ScheduleResult = ApiResult<GetVenueScheduleResponse>.Fail(503, "unavailable"),
      VenueHandler = _ => Task.FromResult(ApiResult<GetVenueResponse>.Ok(profile)),
    };
    var vm = CreateViewModel(api);
    await vm.OnAppearingAsync();
    var read = vm.SelectVenueAsync(venue);
    var local = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, venue.TimeZoneId);
    Assert.Equal(DateOnly.FromDateTime(local.DateTime.AddHours(-4)), Assert.Single(api.ScheduleQueries).From);
    Assert.Equal(profile.CoverImageUrl, vm.DetailCoverImageUrl);
    scheduleGate.SetResult(true);
    await read;
    Assert.NotNull(vm.DetailError);
    profile = profile with { CoverImageUrl = "https://images.test/new.jpg" };
    await vm.RefreshSnapshotAsync(new HashSet<Guid> { venue.VenueId }, TestContext.Current.CancellationToken);
    Assert.Equal(profile.CoverImageUrl, vm.DetailCoverImageUrl);
    profile = profile with { CoverImageUrl = null };
    await vm.RefreshVisibleAsync();
    Assert.Null(vm.DetailCoverImageUrl);
  }

  [Fact]
  public async Task Delayed_cover_from_a_previous_selection_cannot_replace_the_new_venues_cover()
  {
    var first = new RadarVenue(Guid.NewGuid(), "Club A", 13.74, 100.58, 1.2, "Main Street");
    var second = first with { VenueId = Guid.NewGuid(), VenueName = "Club B" };
    var firstProfile = new GetVenueResponse(first.VenueId, first.VenueName, "", 0, 0, [], CoverImageUrl: "https://images.test/first.jpg");
    var secondProfile = firstProfile with { Id = second.VenueId, Name = second.VenueName, CoverImageUrl = "https://images.test/second.jpg" };
    var delayed = new TaskCompletionSource<ApiResult<GetVenueResponse>>(TaskCreationOptions.RunContinuationsAsynchronously);
    var api = new FakeCozyApi
    {
      VenueHandler = id => id == first.VenueId ? delayed.Task : Task.FromResult(ApiResult<GetVenueResponse>.Ok(secondProfile)),
    };
    var vm = CreateViewModel(api);
    var pending = vm.SelectVenueAsync(first);
    await vm.SelectVenueAsync(second);
    delayed.SetResult(ApiResult<GetVenueResponse>.Ok(firstProfile));
    await pending;
    Assert.Equal(secondProfile.CoverImageUrl, vm.DetailCoverImageUrl);
    await vm.SelectVenueAsync(null);
    Assert.Null(vm.DetailCoverImageUrl);
  }

  [Fact]
  public async Task Dismissing_a_venue_ignores_a_schedule_response_already_in_flight()
  {
    var venue = new RadarVenue(Guid.NewGuid(), "Club", 13.74, 100.58, 1.2, "32 Main Street");
    var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var gig = new ScheduleGig(Guid.NewGuid(), new(2026, 12, 1), new(19, 0), new(20, 0), false, "Show", []);
    var api = new FakeCozyApi
    {
      ScheduleResult = ApiResult<GetVenueScheduleResponse>.Ok(new(venue.VenueId, venue.VenueName, [gig])),
      ScheduleGate = gate,
    };
    var vm = CreateViewModel(api);
    var read = vm.SelectVenueAsync(venue);
    await vm.SelectVenueAsync(null);
    gate.SetResult(true);
    await read;
    Assert.Null(vm.SelectedVenue);
    Assert.Empty(vm.DetailSchedule);
    Assert.False(vm.IsDetailLoading);
  }

  [Fact]
  public async Task A_deal_at_a_genre_filtered_venue_is_not_counted_as_visible()
  {
    var venueId = Guid.NewGuid();
    var now = DateTimeOffset.UtcNow;
    var offer = new Cozy.Contracts.Features.Promotions.PublicOffer(Guid.NewGuid(), venueId, "Table", "",
      Cozy.Contracts.Features.Promotions.OfferKind.Percent, 10, "", "", now.AddHours(1), now, now.AddHours(2), 1, 1, true, []);
    var api = new FakeCozyApi
    {
      SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([], [new(venueId, "Club", 13, 100, 1, [offer])], [])),
    };
    var viewModel = CreateViewModel(api);

    await viewModel.SelectGenreAsync(new(Guid.NewGuid(), "indie", "Indie"));

    Assert.Empty(viewModel.NearbyVenues);
    Assert.Empty(api.Impressions);
  }

  [Fact]
  public async Task Venue_with_only_a_deal_has_one_marker_and_one_impression_until_it_ends()
  {
    var api = new FakeCozyApi();
    var venue = Guid.NewGuid();
    var now = DateTimeOffset.UtcNow;
    var offer = new Cozy.Contracts.Features.Promotions.PublicOffer(Guid.NewGuid(), venue, "Late table", "",
      Cozy.Contracts.Features.Promotions.OfferKind.Percent, 10, "", "", now.AddHours(1), now, now.AddHours(2), 1, 1, true, []);
    api.SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([], [new(venue, "Venue", 13, 100, 1, [offer])]));
    var vm = CreateViewModel(api: api);
    await vm.OnAppearingAsync();
    await vm.SelectEventAsync(Assert.Single(vm.Events));
    await vm.RefreshVisibleAsync();
    Assert.Equal(offer.Id, Assert.Single(api.Impressions));
    Assert.Equal(venue, vm.SelectedEvent?.VenueId);
    api.SearchRadarHandler = _ => ApiResult<SearchRadarResponse>.Ok(new([]));
    await vm.RefreshVisibleAsync();
    Assert.Empty(vm.Events);
    Assert.Null(vm.SelectedEvent);
  }

  private static TaskCompletionSource<bool> HoldSearches(FakeCozyApi api)
  {
    var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    api.SearchGate = gate;
    return gate;
  }

  private static RadarEvent CreateRadarEvent(Guid venueId) => new(
    Guid.NewGuid(),
    Guid.NewGuid(),
    "Headliner",
    "https://cdn.cozy.test/headliner.jpg",
    venueId,
    "MOON Bar",
    "ทองหล่อ",
    13.7401,
    100.5821,
    new DateTime(2026, 11, 17, 21, 0, 0),
    350m,
    "THB",
    1.2,
    [Guid.Parse("00000000-0000-0000-0000-000000000042")]);

  private static RadarViewModel CreateViewModel(
    FakeCozyApi? api = null,
    FakeLocationProvider? location = null)
  {
    var viewModel = new RadarViewModel(
      api ?? new FakeCozyApi(),
      location ?? new FakeLocationProvider(new LocationResult(LocationStatus.Granted, DevicePoint)));

    viewModel.AttachMap(new FakeMapSurface());

    return viewModel;
  }
}
