namespace Cozy.Mobile.Shared.Location;

using Cozy.Mobile.Core.Location;
using DeviceFix = Microsoft.Maui.Devices.Sensors.Location;

/// <summary>
/// Resolves the device location through MAUI Essentials: asks for the "when in use" permission and then
/// for a medium-accuracy fix. It reports Denied/Unavailable honestly and never substitutes a sample point
/// — the radar view model owns the Thonglor fallback.
/// </summary>
public sealed class MauiLocationProvider : ILocationProvider
{
  /// <summary>How long the platform may take to produce a fix before the request is abandoned.</summary>
  private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
  private Task<LocationResult>? _warmup;
  private CancellationToken _warmupToken;
  private DeviceFix? _lastFix;

  public Task<LocationResult> GetCurrentAsync(CancellationToken cancellationToken = default) =>
    ResolveAsync(false, cancellationToken);

  public Task<LocationResult> GetRecentOrCurrentAsync(CancellationToken cancellationToken) =>
    ResolveAsync(true, cancellationToken);

  public async Task WarmIfGrantedAsync(CancellationToken token)
  {
    if (_warmup is not null)
    {
      return;
    }
    _warmupToken = token;
    _warmup = ResolveAsync(true, token, requestPermission: false);
    try
    {
      await _warmup;
    }
    finally
    {
      _warmup = null;
    }
  }

  private async Task<LocationResult> ResolveAsync(bool allowRecent, CancellationToken cancellationToken, bool requestPermission = true)
  {
    try
    {
      if (cancellationToken.IsCancellationRequested)
      {
        return Unavailable();
      }

      var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();

      if (status != PermissionStatus.Granted && requestPermission)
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

      if (allowRecent)
      {
        if (requestPermission && _warmup is { } pending)
        {
          var warmupToken = _warmupToken;
          var result = await pending.WaitAsync(cancellationToken);
          if (!warmupToken.IsCancellationRequested && result.Status != LocationStatus.Denied)
          {
            return result;
          }
        }
        var recent = IsRecent(_lastFix) ? _lastFix : await ReadRecentAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (recent is not null)
        {
          _lastFix = recent;
          return new LocationResult(LocationStatus.Granted, new GeoPoint(recent.Latitude, recent.Longitude));
        }
      }

      var location = await Geolocation.Default.GetLocationAsync(
        new GeolocationRequest(GeolocationAccuracy.Medium, RequestTimeout),
        cancellationToken);
      cancellationToken.ThrowIfCancellationRequested();
      _lastFix = location;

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

  private static bool IsRecent(DeviceFix? fix) =>
    fix?.Accuracy is >= 0 and <= 100 && (DateTimeOffset.UtcNow - fix.Timestamp).TotalSeconds is >= 0 and <= 60;

  private static async Task<DeviceFix?> ReadRecentAsync()
  {
    try
    {
      var fix = await Geolocation.Default.GetLastKnownLocationAsync();
      if (IsRecent(fix))
      {
        return fix;
      }
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
    return null;
  }
}
