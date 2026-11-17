namespace Cozy.Mobile.Tests;

using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Radar;
using Cozy.Mobile.Tests.Fakes;
using Xunit;

public sealed class RadarViewModelTests
{
  private static readonly GeoPoint DevicePoint = new(13.7500, 100.5900);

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
    var viewModel = CreateViewModel(api: api);

    var supersededByMiddle = viewModel.SetRadiusAsync(2);
    var supersededByLast = viewModel.SetRadiusAsync(3);
    await viewModel.SetRadiusAsync(4);
    await Task.WhenAll(supersededByMiddle, supersededByLast);

    var query = Assert.Single(api.SearchRadarQueries);
    Assert.Equal(4d, query.RadiusKm);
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
    Assert.Equal("boom", viewModel.Error);
    Assert.Empty(viewModel.Events);
  }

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
