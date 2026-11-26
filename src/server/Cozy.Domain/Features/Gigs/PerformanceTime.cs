namespace Cozy.Domain.Features.Gigs;

using Cozy.Domain.Common;

public enum GigStatus { Published = 1, Cancelled = 2, Archived = 3 }

public static class PerformanceTime
{
  public const string Bangkok = "Asia/Bangkok";
  public static DateOnly CalendarDate(DateTimeOffset now, string zoneId)
  {
    return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, zoneId).DateTime);
  }

  public static DateOnly ServiceDate(DateTimeOffset now, string zoneId)
  {
    var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zoneId));
    return DateOnly.FromDateTime(local.DateTime.AddHours(-4));
  }

  public static DateTimeOffset Instant(DateOnly date, TimeOnly time, string zoneId)
  {
    var local = date.ToDateTime(time);
    var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);

    if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
    {
      throw new DomainException("gig_time_invalid", "Choose an unambiguous local time for the stage.");
    }

    return TimeZoneInfo.ConvertTimeToUtc(local, zone);
  }
}
