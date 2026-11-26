namespace Cozy.Mobile.Core.Location;

/// <summary>WGS84 coordinates from the device location service (or the sample fallback).</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude);

public enum LocationStatus
{
  Granted,
  Denied,
  Unavailable,
}

/// <summary>Outcome of a location request: a point only when permission was granted.</summary>
public sealed record LocationResult(LocationStatus Status, GeoPoint? Point);

/// <summary>Wraps the platform location service + permission prompt so the view model stays testable.</summary>
public interface ILocationProvider
{
  Task<LocationResult> GetCurrentAsync(CancellationToken cancellationToken = default);

  Task<LocationResult> GetRecentOrCurrentAsync(CancellationToken cancellationToken) =>
    GetCurrentAsync(cancellationToken);
}

/// <summary>The radar's map defaults when there is no usable device location.</summary>
public static class RadarDefaults
{
  /// <summary>Thonglor, Bangkok — the sample center when location is denied or unavailable.</summary>
  public static readonly GeoPoint Thonglor = new(13.7400, 100.5820);

  public const double DefaultRadiusKm = 5;

  public const double MinRadiusKm = 1;

  public const double MaxRadiusKm = 30;
}
