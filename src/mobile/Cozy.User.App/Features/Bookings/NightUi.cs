namespace Cozy.User.App.Features.Bookings;

using System.Globalization;
using System.Resources;
using Cozy.Contracts.Features.Bookings;

internal static class NightUi
{
  private static readonly ResourceManager Strings = new("Cozy.User.App.Features.Bookings.NightStrings", typeof(NightUi).Assembly);
  internal static string T(string key, params object?[] values)
  {
    var value = Strings.GetString(key, CultureInfo.CurrentUICulture) ?? key;
    return values.Length == 0 ? value : string.Format(CultureInfo.CurrentCulture, value, values);
  }

  internal static string Amount(decimal value, string currency = "THB") =>
    (currency == "THB" ? "฿" : currency + " ") + value.ToString("#,##0.##", CultureInfo.CurrentCulture);

  internal static string? ServiceDateLabel(DateOnly? date, bool longDate = false)
  {
    if (date is not { } day)
    {
      return null;
    }
    var culture = CultureInfo.CurrentCulture;
    if (culture.TwoLetterISOLanguageName == "th")
    {
      var year = new ThaiBuddhistCalendar().GetYear(day.ToDateTime(TimeOnly.MinValue));
      return $"{day.ToString(longDate ? "dddd d MMMM" : "ddd d MMM", culture)} {year}";
    }
    return day.ToString(longDate ? "D" : "ddd, d MMM yyyy", culture);
  }

  internal static string Error<TData>(Cozy.Mobile.Core.Api.ApiResult<TData> result) => result.Code switch
  {
    (int)BookingErrorCode.StockUnavailable => T("StockUnavailable"),
    (int)BookingErrorCode.SelectionChanged => T("SelectionChanged"),
    (int)BookingErrorCode.HoldExpired => T("Expired"),
    (int)BookingErrorCode.CheckoutStarted => T("CheckoutStarted"),
    (int)BookingErrorCode.RequestKeyConflict => T("RequestKeyConflict"),
    _ => result.UserMessage ?? T("NetworkError")
  };

  internal static string When(DateTimeOffset time, string? zone)
  {
    if (!string.IsNullOrWhiteSpace(zone))
    {
      try { time = TimeZoneInfo.ConvertTime(time, TimeZoneInfo.FindSystemTimeZoneById(zone)); }
      catch (TimeZoneNotFoundException) { }
      catch (InvalidTimeZoneException) { }
    }
    return time.ToString("ddd d MMM · HH:mm", CultureInfo.CurrentCulture);
  }
}
