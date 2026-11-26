namespace Cozy.Mobile.Tests;

using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Core.Map;
using Xunit;

public sealed class RadarProjectionTests
{
  [Theory]
  [InlineData(400, 800)]
  [InlineData(800, 400)]
  public void Search_circle_fits_the_viewport_and_zoom_tracks_the_selected_kilometres(int width, int height)
  {
    var radius = RadarProjection.DisplayRadius(width, height);
    Assert.Equal(188d, radius);
    var center = new GeoPoint(0, 0);
    var nearby = Pin(0, 0.0045);
    var previousOffset = double.PositiveInfinity;
    for (var km = RadarDefaults.MinRadiusKm; km <= RadarDefaults.MaxRadiusKm; km += 0.5)
    {
      var group = Assert.Single(RadarProjection.Place([nearby], center, km, radius, 30));
      Assert.True(group.X < previousOffset);
      Assert.InRange(group.X / radius * km, 0.49, 0.51);
      previousOffset = group.X;
      var boundary = Pin(0, km / 6371 * 180 / Math.PI);
      Assert.Equal(radius, Assert.Single(RadarProjection.Place([boundary], center, km, radius, 30)).X, 7);
    }
  }

  [Fact]
  public void Pins_use_the_same_scale_as_the_ring_and_exclude_points_outside_it()
  {
    var east = Pin(0, 0.009);
    var north = Pin(0.009, 0);
    var outside = Pin(0, 0.02);
    var groups = RadarProjection.Place([east, north, outside], new GeoPoint(0, 0), 2, 100, 20);

    Assert.Equal(2, groups.Count);
    Assert.InRange(groups[0].X, 49.9, 50.1);
    Assert.InRange(groups[0].Y, -0.01, 0.01);
    Assert.InRange(groups[1].X, -0.01, 0.01);
    Assert.InRange(groups[1].Y, -50.1, -49.9);
    Assert.Empty(RadarProjection.Place([east, north], new GeoPoint(0, 0), 1, 100, 20));
  }

  [Fact]
  public void Cluster_features_a_live_artist_over_a_store_or_upcoming_artist()
  {
    var store = Pin(0, 0);
    var upcoming = Pin(0, 0) with { HasArtist = true };
    var live = Pin(0, 0) with { HasArtist = true, IsPerforming = true };
    var group = Assert.Single(RadarProjection.Place([store, upcoming, live], new GeoPoint(0, 0), 1, 100, 30));
    Assert.Equal(live, group.Representative);
    Assert.Equal(new[] { store, upcoming, live }, group.Pins);
  }

  [Fact]
  public void Overlapping_venues_share_a_tappable_group_across_the_date_line()
  {
    var first = Pin(0, -179.999);
    var second = Pin(0.0001, -179.999);
    var group = Assert.Single(RadarProjection.Place([first, second], new GeoPoint(0, 179.999), 1, 100, 20));
    Assert.InRange(group.X, 22, 23);
    Assert.Equal(new[] { first, second }, group.Pins);
  }

  private static MapPin Pin(double latitude, double longitude) =>
    new(Guid.NewGuid(), latitude, longitude, null, "Venue", "");
}
