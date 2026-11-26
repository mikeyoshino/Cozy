namespace Cozy.User.App.Features.Bookings;

using System.Globalization;
using System.Resources;

public static class BookingText
{
  private static readonly ResourceManager Resources = new(typeof(BookingText));

  public static string ReserveFromRadar => Get(nameof(ReserveFromRadar));

  internal static string Get(string key, params object?[] arguments)
  {
    var format = Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
    return arguments.Length == 0 ? format : string.Format(CultureInfo.CurrentCulture, format, arguments);
  }
}
