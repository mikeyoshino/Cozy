namespace Cozy.Infrastructure.Features.Venues;

using System.Text.Json;
using Cozy.Contracts.Features.Bookings;

public sealed class VenueBookingProfileReader(IUnitOfWork work, TimeProvider clock) : IVenueBookingProfile
{
  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

  public async Task<VenueBookingProfile> ReadAsync(Guid venueId, string zone, CancellationToken ct)
  {
    var row = await work.Repository<VenueBookingRules>().FindByKeyAsync([venueId], ct);
    if (row is null)
    {
      return new(null, null);
    }
    var settings = JsonSerializer.Deserialize<BookingSettings>(row.SettingsJson, Json);
    var date = PerformanceTime.ServiceDate(clock.GetUtcNow(), zone);
    var exception = await work.Repository<BookingDateOverride>().FindByKeyAsync([venueId, date], ct);
    var special = exception == null ? null : JsonSerializer.Deserialize<BookingException>(exception.DetailsJson, Json);
    var hours = special?.Closed == true ? null :
      special?.OverrideHours ?? settings?.WeeklyHours.FirstOrDefault(x => x.Day == date.DayOfWeek)?.Hours;
    return new(settings?.CoverImageUrl, hours == null ? null : $"{hours.OpensAt:HH:mm}–{hours.ClosesAt:HH:mm}");
  }
}
