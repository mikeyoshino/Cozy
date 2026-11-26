namespace Cozy.Club.Web;

using Cozy.Contracts.Club;

public sealed record StudioVenue(Guid Id, string Name, IReadOnlyCollection<ClubPermission> Permissions, string TimeZoneId = "Asia/Bangkok")
{
  private TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
  public DateTime Local(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Zone).DateTime;
  public DateTimeOffset Instant(DateTime local)
  {
    var time = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);

    if (Zone.IsInvalidTime(time) || Zone.IsAmbiguousTime(time))
    {
      throw new ArgumentException($"เวลานี้ไม่มีอยู่จริงหรือซ้ำกันในเขตเวลา {TimeZoneId}");
    }

    return new DateTimeOffset(time, Zone.GetUtcOffset(time)).ToUniversalTime();
  }
  public bool HasAny(IReadOnlyList<ClubPermission> permissions) => permissions.Any(Has);

  public bool Has(ClubPermission permission) => Permissions.Contains(permission);
  public string Path(string suffix) => $"api/v1/club/venues/{Id:D}/{suffix}";
}
