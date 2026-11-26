namespace Cozy.Mobile.Core.Map;

using Cozy.Mobile.Core.Location;

public sealed record RadarPinGroup(double X, double Y, List<MapPin> Pins)
{
  public MapPin Representative => Pins.FirstOrDefault(pin => pin.IsPerforming)
    ?? Pins.FirstOrDefault(pin => pin.HasArtist) ?? Pins[0];
}

public static class RadarProjection
{
  private const double EarthRadiusKm = 6371;
  private const double Radians = Math.PI / 180;

  public const double DetailCenterHeightFraction = 0.27;
  public const double ViewportInset = 12;

  /// <summary>Fit the entire search circle inside the shorter side of the map.</summary>
  public static double DisplayRadius(double width, double height) =>
    Math.Max(1, Math.Min(width, height) / 2 - ViewportInset);

  /// <summary>Project great-circle distance and bearing onto a north-up radar in display units.</summary>
  public static IReadOnlyList<RadarPinGroup> Place(IEnumerable<MapPin> pins, GeoPoint center,
    double radiusKm, double ringRadius, double markerDiameter)
  {
    var points = new List<(MapPin Pin, double X, double Y)>();
    var latitude = center.Latitude * Radians;
    foreach (var pin in pins)
    {
      var targetLatitude = pin.Latitude * Radians;
      var deltaLongitude = (pin.Longitude - center.Longitude) * Radians;
      var east = Math.Cos(targetLatitude) * Math.Sin(deltaLongitude);
      var north = Math.Cos(latitude) * Math.Sin(targetLatitude)
        - Math.Sin(latitude) * Math.Cos(targetLatitude) * Math.Cos(deltaLongitude);
      var dot = Math.Sin(latitude) * Math.Sin(targetLatitude)
        + Math.Cos(latitude) * Math.Cos(targetLatitude) * Math.Cos(deltaLongitude);
      var length = Math.Sqrt(east * east + north * north);
      var distanceKm = EarthRadiusKm * Math.Atan2(length, dot);
      if (distanceKm > radiusKm + 1e-9)
      {
        continue;
      }

      var scale = length == 0 ? 0 : distanceKm / radiusKm * ringRadius / length;
      var x = east * scale;
      var y = -north * scale;
      points.Add((pin, x, y));
    }

    return GroupProjected(points, markerDiameter);
  }

  public static IReadOnlyList<RadarPinGroup> GroupProjected(IEnumerable<(MapPin Pin, double X, double Y)> points,
    double markerDiameter)
  {
    var groups = new List<RadarPinGroup>();
    foreach (var (pin, x, y) in points)
    {
      var group = groups.FirstOrDefault(g =>
        (g.X - x) * (g.X - x) + (g.Y - y) * (g.Y - y) < markerDiameter * markerDiameter);
      if (group is null)
      {
        groups.Add(new RadarPinGroup(x, y, [pin]));
      }
      else
      {
        group.Pins.Add(pin);
      }
    }

    return groups;
  }
}
