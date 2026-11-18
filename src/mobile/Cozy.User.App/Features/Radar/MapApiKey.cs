namespace Cozy.User.App.Features.Radar;

/// <summary>
/// Tells the radar page whether a real Google Maps Android API key is configured.
/// </summary>
/// <remarks>
/// The key lives in AndroidManifest.xml as <c>com.google.android.geo.API_KEY</c>. On this machine it is the
/// placeholder, so the native map renders a blank beige sheet; the radar page then shows the designed
/// <see cref="FallbackMapView"/> instead. The moment a real key is dropped into the manifest this returns
/// true, the native map takes over and the fallback layer stays hidden.
/// </remarks>
internal static class MapApiKey
{
  private const string MetadataName = "com.google.android.geo.API_KEY";

  private const string Placeholder = "REPLACE_WITH_GOOGLE_MAPS_API_KEY";

#if ANDROID
  public static bool IsConfigured()
  {
    try
    {
      var context = Android.App.Application.Context;

      if (context.PackageManager is not { } packageManager || context.PackageName is not { } packageName)
      {
        return false;
      }

      var applicationInfo = packageManager.GetApplicationInfo(
        packageName,
        Android.Content.PM.PackageInfoFlags.MetaData);

      if (applicationInfo?.MetaData is not { } metadata)
      {
        return false;
      }

      var value = metadata.GetString(MetadataName);

      return !string.IsNullOrWhiteSpace(value)
        && !string.Equals(value, Placeholder, StringComparison.Ordinal);
    }
    catch (Exception)
    {
      // A missing application entry or metadata bundle means no usable key either.
      return false;
    }
  }
#else
  public static bool IsConfigured() => true;
#endif
}
