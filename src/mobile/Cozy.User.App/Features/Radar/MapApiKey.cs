namespace Cozy.User.App.Features.Radar;

/// <summary>
/// Tells the radar page whether a real Google Maps Android API key is configured.
/// </summary>
/// <remarks>
/// The bundled street map is displayed until a configured native map is ready.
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
  public static bool IsConfigured()
  {
    return typeof(MapApiKey).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
      .OfType<System.Reflection.AssemblyMetadataAttribute>().Any(value => value.Key == "CozyIosMapsKey" && !string.IsNullOrWhiteSpace(value.Value) && value.Value != Placeholder);
  }
#endif
}
