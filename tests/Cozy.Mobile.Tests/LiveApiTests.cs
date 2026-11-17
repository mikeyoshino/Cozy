namespace Cozy.Mobile.Tests;

using Cozy.Contracts.Features.Feed.GetFeed;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Mobile.Core.Api;
using Xunit;

/// <summary>
/// Round-trips the real client against a running API. Skipped unless COZY_API_URL is set, e.g.
/// <c>$env:COZY_API_URL='http://localhost:5080'</c> with the API and Postgres running.
/// </summary>
public sealed class LiveApiTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  private static string? BaseUrl => Environment.GetEnvironmentVariable("COZY_API_URL");

  [Fact]
  public async Task Feed_round_trip()
  {
    Assert.SkipWhen(string.IsNullOrWhiteSpace(BaseUrl), "set COZY_API_URL to run against a live API");

    var api = CreateApi();

    var result = await api.GetFeedAsync(new GetFeedQuery(), Token);

    Assert.True(result.Success, result.Message);
    Assert.NotNull(result.Data);
  }

  [Fact]
  public async Task Radar_round_trip()
  {
    Assert.SkipWhen(string.IsNullOrWhiteSpace(BaseUrl), "set COZY_API_URL to run against a live API");

    var api = CreateApi();

    var result = await api.SearchRadarAsync(new SearchRadarQuery(13.7699, 100.5730, 10, null), Token);

    Assert.True(result.Success, result.Message);
  }

  [Fact]
  public async Task Unknown_venue_returns_the_business_code()
  {
    Assert.SkipWhen(string.IsNullOrWhiteSpace(BaseUrl), "set COZY_API_URL to run against a live API");

    var api = CreateApi();

    var result = await api.GetVenueAsync(new Cozy.Contracts.Features.Venues.GetVenue.GetVenueQuery(Guid.NewGuid()), Token);

    Assert.False(result.Success);
    Assert.Equal(1100, result.Code);
  }

  private static CozyApi CreateApi() =>
    new(new HttpClient { BaseAddress = new Uri(BaseUrl!, UriKind.Absolute) });
}
