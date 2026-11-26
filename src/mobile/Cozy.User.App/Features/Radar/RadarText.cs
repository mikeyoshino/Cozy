namespace Cozy.User.App.Features.Radar;

using System.Globalization;
using System.Resources;

internal static class RadarText
{
  private static readonly ResourceManager Resources = new("Cozy.User.App.Features.Radar.RadarStrings", typeof(RadarText).Assembly);

  public static string Get(string key, params object[] values)
  {
    return string.Format(CultureInfo.CurrentCulture, Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key, values);
  }
}
