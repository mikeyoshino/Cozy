namespace Cozy.Mobile.Shared.Location;

using Cozy.Mobile.Core.Location;

/// <summary>
/// Resolves the device location through MAUI Essentials: asks for the "when in use" permission and then
/// for a medium-accuracy fix. It reports Denied/Unavailable honestly and never substitutes a sample point
/// — the radar view model owns the Thonglor fallback.
/// </summary>
public sealed class MauiLocationProvider : ILocationProvider
{
  /// <summary>How long the platform may take to produce a fix before the request is abandoned.</summary>
  private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

  public async Task<LocationResult> GetCurrentAsync(CancellationToken cancellationToken = default)
  {
    try
    {
      if (cancellationToken.IsCancellationRequested)
      {
        return Unavailable();
      }

      var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();

      if (status != PermissionStatus.Granted)
      {
        status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
      }

      if (status != PermissionStatus.Granted)
      {
        return new LocationResult(LocationStatus.Denied, null);
      }

      // The permission prompt cannot observe the token, so re-check before the location call.
      if (cancellationToken.IsCancellationRequested)
      {
        return Unavailable();
      }

      if (!Geolocation.Default.IsEnabled)
      {
        return Unavailable();
      }

      var location = await Geolocation.Default.GetLocationAsync(
        new GeolocationRequest(GeolocationAccuracy.Medium, RequestTimeout),
        cancellationToken);

      return location is null
        ? Unavailable()
        : new LocationResult(LocationStatus.Granted, new GeoPoint(location.Latitude, location.Longitude));
    }
    catch (FeatureNotSupportedException)
    {
      return new LocationResult(LocationStatus.Denied, null);
    }
    catch (PermissionException)
    {
      return new LocationResult(LocationStatus.Denied, null);
    }
    catch (Exception)
    {
      // A cancelled request, disabled location services, a provider timeout or a transient platform
      // error all mean the same thing to the caller: no usable fix (there is no "cancelled" status).
      return Unavailable();
    }
  }

  private static LocationResult Unavailable() => new(LocationStatus.Unavailable, null);
}
