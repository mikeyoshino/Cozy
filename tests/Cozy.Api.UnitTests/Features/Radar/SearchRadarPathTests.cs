namespace Cozy.Server.UnitTests.Features.Radar;

using Cozy.Contracts.Features.Radar.SearchRadar;
using Xunit;

public sealed class SearchRadarPathTests
{
  [Fact]
  public void Path_includes_each_genre_id()
  {
    var first = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
    var second = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");

    var path = new SearchRadarQuery(13.74, 100.58, 5, [first, second], 12).Path;

    Assert.Contains($"genreIds={first}", path);
    Assert.Contains($"genreIds={second}", path);
    Assert.Equal(
      "api/v1/radar?latitude=13.74&longitude=100.58&radiusKm=5&take=12"
      + "&genreIds=0f8fad5b-d9cb-469f-a165-70867728950e"
      + "&genreIds=7c9e6679-7425-40de-944b-e07fc1f90ae7",
      path);
  }

  [Fact]
  public void Path_omits_genre_segment_when_no_genres()
  {
    var withoutGenres = new SearchRadarQuery(13.74, 100.58, 5, null).Path;
    var withEmptyGenres = new SearchRadarQuery(13.74, 100.58, 5, []).Path;

    Assert.Equal("api/v1/radar?latitude=13.74&longitude=100.58&radiusKm=5&take=30", withoutGenres);
    Assert.DoesNotContain("genreIds=", withoutGenres);
    Assert.Equal(withoutGenres, withEmptyGenres);
  }
}
