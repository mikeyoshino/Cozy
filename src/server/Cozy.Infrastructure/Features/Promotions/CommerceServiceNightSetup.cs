namespace Cozy.Infrastructure.Features.Promotions;

using System.Text.Json;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Gigs;
using Cozy.Infrastructure.Features.Artists;
using Cozy.Infrastructure.Features.Venues;

public sealed partial class CommerceService
{
  private IRepository<T> Catalog<T>() where T : class => unitOfWork.Repository<T>();
  private static T ReadJson<T>(string json) => JsonSerializer.Deserialize<T>(json)!;
  private async Task<BookingSettings> Rules(Guid venue, CancellationToken ct)
  {
    var row = await Catalog<VenueBookingRules>().Query().AsNoTracking().SingleOrDefaultAsync(x => x.VenueId == venue, ct);
    return row == null ? BookingSettings.Default : ReadJson<BookingSettings>(row.SettingsJson);
  }

  public async Task<BookingSettings> GetBookingSettings(Guid venue, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.BookingSettingsManage);
    return await Rules(venue, ct);
  }

  internal static DateTimeOffset NightInstant(DateOnly date, TimeOnly time, string zone)
  {
    return PerformanceTime.Instant(time.Hour < 4 ? date.AddDays(1) : date, time, zone);
  }

  private static bool ValidHours(BookingHours? hours)
  {
    if (hours == null)
    {
      return false;
    }
    // A service night begins at 04:00 and can continue until 04:00 the following day.
    int opens = (hours.OpensAt.Hour + 20) % 24 * 60 + hours.OpensAt.Minute;
    int closes = (hours.ClosesAt.Hour + 20) % 24 * 60 + hours.ClosesAt.Minute;
    return (closes == 0 || closes > opens) && hours.OpensAt.Ticks % TimeSpan.TicksPerMinute == 0 &&
      hours.ClosesAt.Ticks % TimeSpan.TicksPerMinute == 0;
  }

  private static (DateTimeOffset Start, DateTimeOffset End) HoursRange(DateOnly date, BookingHours hours, string zone)
  {
    var end = hours.ClosesAt == new TimeOnly(4, 0) ? PerformanceTime.Instant(date.AddDays(1), hours.ClosesAt, zone)
      : NightInstant(date, hours.ClosesAt, zone);
    return (NightInstant(date, hours.OpensAt, zone), end);
  }

  public Task<BookingSettings> SaveBookingSettings(Guid venue, BookingSettings input, CancellationToken ct, byte[]? coverImage = null)
    => Write(venue, async () =>
    {
      await Require(venue, ct, ClubPermission.BookingSettingsManage);
      Check(input.WeeklyHours is { Length: <= 7 } && input.WeeklyHours.All(x => x != null && Enum.IsDefined(x.Day) && ValidHours(x.Hours)) &&
        input.WeeklyHours.DistinctBy(x => x.Day).Count() == input.WeeklyHours.Length, "weeklyHours", "Specify one valid opening interval per open service day.");
      Check(input.HorizonDays is >= 1 and <= 366 && input.CutoffMinutesBeforeClose is >= 0 and <= 1440 &&
        input.ArrivalStepMinutes is >= 1 and <= 240 && input.HoldMinutes is >= 1 and <= 60 &&
        input.GraceMinutes is >= 0 and <= 240 && input.PartyLimit is >= 1 and <= 100, "settings", "The booking limits are outside their supported range.");
      Check(!string.IsNullOrWhiteSpace(input.PolicyText) && input.PolicyText.Length <= 4000, "policyText", "Provide the venue booking policy.");
      var repo = Catalog<VenueBookingRules>();
      var row = await repo.FindByKeyAsync([venue], ct);
      MatchVersion(row?.Version ?? 0, input.Version);
      var before = row == null ? BookingSettings.Default : ReadJson<BookingSettings>(row.SettingsJson);
      var cover = input.CoverImageUrl?.Trim();
      if (coverImage is not null)
      {
        Check(coverImage is { Length: > 0 and <= ArtistImageUpload.MaxBytes }, "image", "Select a JPG or PNG image up to 5 MB.");
        var extension = ArtistImageFormat.Extension(coverImage);
        Check(extension is not null, "image", "The image must be a valid JPG or PNG file.");
        var fileName = ArtistImageStore.FileName(coverImage, extension!);
        await images.WriteAsync(venue, fileName, coverImage, ct);
        cover = ArtistImageStore.ImageUrl(venue, fileName);
      }
      else if (!string.IsNullOrEmpty(cover))
      {
        var existing = cover == before.CoverImageUrl;
        bool validLink = Uri.TryCreate(cover, UriKind.Absolute, out var image) && image.UserInfo.Length == 0 &&
          (image.Scheme == Uri.UriSchemeHttps || existing && image.Scheme == Uri.UriSchemeHttp);
        Check(cover.Length <= 2048 && (validLink || existing && ArtistImageStore.IsVenueImageUrl(venue, cover)),
          "coverImageUrl", "Choose an absolute HTTPS cover image URL.");
      }
      if (row == null)
      {
        row = new() { VenueId = venue };
        repo.Add(row);
      }
      var policy = input.PolicyText.Trim();
      var result = input with
      {
        Version = ++row.Version,
        PolicyText = policy,
        CoverImageUrl = string.IsNullOrEmpty(cover) ? null : cover,
        PolicyVersion =
        before.PolicyVersion + (before.PolicyText != policy || before.GraceMinutes != input.GraceMinutes ? 1 : 0)
      };
      row.SettingsJson = Json(result);
      Audit(venue, "booking.settings", venue, before, result);
      return result;
    }, ct);

  private async Task<BookingException?> DateOverride(Guid venue, DateOnly date, CancellationToken ct)
  {
    var row = await Catalog<BookingDateOverride>().Query().AsNoTracking()
      .SingleOrDefaultAsync(x => x.VenueId == venue && x.ServiceDate == date, ct);
    return row == null ? null : ReadJson<BookingException>(row.DetailsJson);
  }

  private static BookingHours? EffectiveHours(BookingSettings rules, BookingException? exception, DateOnly date)
    => exception == null ? rules.WeeklyHours.FirstOrDefault(x => x.Day == date.DayOfWeek)?.Hours :
      exception.Closed ? null : exception.OverrideHours;

  public async Task<BookingException> GetBookingException(Guid venue, DateOnly date, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.BookingSettingsManage);
    var exception = await DateOverride(venue, date, ct);
    var hours = EffectiveHours(await Rules(venue, ct), exception, date);
    return exception ?? new(date, hours == null, hours, "", 0);
  }

  public Task<BookingException> SaveBookingException(Guid venue, DateOnly date, BookingException input, CancellationToken ct)
    => Write(venue, async () =>
    {
      await Require(venue, ct, ClubPermission.BookingSettingsManage);
      Check(input.Date == date && (input.Closed ? input.OverrideHours == null : ValidHours(input.OverrideHours)),
        "overrideHours", "Closed nights have no hours. Reopening a night requires explicit hours.");
      Check(input.Reason != null && input.Reason.Length <= 500, "reason", "Enter a reason of at most 500 characters.");
      var repo = Catalog<BookingDateOverride>();
      var row = await repo.FindByKeyAsync([venue, date], ct);
      MatchVersion(row?.Version ?? 0, input.Version);
      var before = row?.DetailsJson;
      if (row == null)
      {
        row = new() { VenueId = venue, ServiceDate = date };
        repo.Add(row);
      }
      var result = input with { Version = ++row.Version };
      row.DetailsJson = Json(result);
      Audit(venue, "booking.exception", venue, before, result);
      return result;
    }, ct);

  private static BookingNight NightDetails(VenueBookingNight? night, BookingHours? hours)
    => new(night?.Version ?? 0, night?.Published ?? false, night?.PlanRevisionId,
      night?.EnabledProducts.Select(Enum.Parse<BookingProductKind>).ToArray() ?? [], hours);

  public async Task<BookingNight> GetBookingNight(Guid venue, DateOnly date, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.InventoryManage);
    var night = await Catalog<VenueBookingNight>().Query().AsNoTracking().SingleOrDefaultAsync(x => x.VenueId == venue && x.ServiceDate == date, ct);
    return NightDetails(night, EffectiveHours(await Rules(venue, ct), await DateOverride(venue, date, ct), date));
  }

  public Task<BookingNight> SaveBookingNight(Guid venue, DateOnly date, BookingNight input, CancellationToken ct)
    => Write(venue, async () =>
    {
      await Require(venue, ct, ClubPermission.InventoryManage);
      Check(input.EnabledProducts is { Length: <= 3 } && input.EnabledProducts.All(Enum.IsDefined) &&
        input.EnabledProducts.Distinct().Count() == input.EnabledProducts.Length, "enabledProducts", "Specify unique supported product kinds.");
      var repo = Catalog<VenueBookingNight>();
      var row = await repo.FindByKeyAsync([venue, date], ct);
      MatchVersion(row?.Version ?? 0, input.Version);
      var rules = await Rules(venue, ct);
      var hours = EffectiveHours(rules, await DateOverride(venue, date, ct), date);
      if (input.PlanRevisionId.HasValue)
      {
        Found(await Catalog<VenueFloorRevision>().FindAsync(x => x.Id == input.PlanRevisionId && x.VenueId == venue, ct));
      }
      if (input.Published)
      {
        var site = Found(await venueRepository.FindAsync(v => v.Id == new VenueId(venue) && v.IsActive, ct));
        var today = PerformanceTime.ServiceDate(Now, site.TimeZoneId);
        Check(date >= today && date < today.AddDays(rules.HorizonDays) && rules.Version > 0 && hours != null, "serviceDate", "Choose an open night in the booking horizon.");
        Check(input.EnabledProducts!.Length > 0, "enabledProducts", "Enable at least one configured product.");
        bool needTables = input.EnabledProducts.Any(k => k is BookingProductKind.Table or BookingProductKind.Deal);
        var sessions = await tableSessionRepository.Query().AsNoTracking().Where(t => t.VenueId == venue && t.ServiceDate == date &&
          t.PlanRevisionId == input.PlanRevisionId && t.OnSale).ToListAsync(ct);
        Check(!needTables || input.PlanRevisionId.HasValue && sessions.Count > 0, "planRevisionId", "Generate saleable inventory on the selected revision.");
        if (input.EnabledProducts.Contains(BookingProductKind.Deal))
        {
          var offers = await liveOfferRepository.Query().AsNoTracking().Where(o => o.VenueId == venue && !o.Ended && o.EndsAt > Now).ToListAsync(ct);
          Check(offers.Any(o => Terms(o.TermsJson) is { Basis: not null } terms && sessions.Any(s => Matches(s, terms))),
            "enabledProducts", "Configure a deal for a table on this service night.");
        }
        if (input.EnabledProducts.Contains(BookingProductKind.Tickets))
        {
          var gigIds = (await gigRepository.Query().Where(g => g.VenueId == venue && g.Date == date && g.Status == GigStatus.Published)
            .Select(g => g.Id).ToArrayAsync(ct)).Select(g => g.Value).ToArray();
          Check(await ticketTypeRepository.Query().AnyAsync(t => gigIds.Contains(t.GigId) && t.BookingVersion > 0, ct),
            "enabledProducts", "Configure a ticket tier for a published performance on this night.");
        }
      }
      var before = NightDetails(row, hours);
      if (row == null)
      {
        row = new() { VenueId = venue, ServiceDate = date };
        repo.Add(row);
      }
      if (row.PlanRevisionId != input.PlanRevisionId && row.PlanRevisionId.HasValue)
      {
        var ids = tableSessionRepository.Query().Where(t => t.VenueId == venue && t.ServiceDate == date).Select(t => (Guid?)t.Id);
        Check(!await Occupied(venue, Now).AnyAsync(b => ids.Contains(b.InventoryId), ct), "planRevisionId", "This night's layout is in use by a booking.", 409);
      }
      row.Version++;
      row.Published = input.Published;
      row.PlanRevisionId = input.PlanRevisionId;
      row.EnabledProducts = input.EnabledProducts!.Select(k => k.ToString()).ToArray();
      var result = NightDetails(row, hours);
      Audit(venue, "booking.night", venue, before, new { date, result });
      return result;
    }, ct);
}
