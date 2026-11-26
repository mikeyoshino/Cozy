namespace Cozy.Club.Web.Components.Pages.Bookings;

using System.Globalization;
using System.Net;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Gigs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

public partial class BookingSettingsPanel
{
  [Parameter] public bool HoursOnly { get; set; }
  private sealed class DayRow(DayOfWeek day)
  {
    public DayOfWeek Day { get; } = day;
    public bool Enabled { get; set; }
    public TimeOnly Opens { get; set; } = new(18, 0);
    public TimeOnly Closes { get; set; } = new(2, 0);
  }

  private readonly DayRow[] Week = Enum.GetValues<DayOfWeek>().Select(day => new DayRow(day)).ToArray();
  private BookingSettings Settings = BookingSettings.Default;
  private int Horizon, Cutoff, Step, Hold, Grace, Party, ExceptionVersion;
  private string? Policy, Cover, Reason;
  private IBrowserFile? CoverFile;
  private string? CoverError;
  private int CoverInputKey;
  private bool IsStoredCover => Cover?.StartsWith("/media/artists/", StringComparison.Ordinal) == true;
  private string? CoverLink { get => IsStoredCover ? null : Cover; set => Cover = value; }
  private string? PreviewCover => IsStoredCover || Uri.TryCreate(Cover, UriKind.Absolute, out var uri) &&
    (uri.Scheme == Uri.UriSchemeHttps || Cover == Settings.CoverImageUrl && uri.Scheme == Uri.UriSchemeHttp) ? Cover : null;
  private DateOnly ExceptionDate;
  private bool Closed;
  private TimeOnly OverrideOpens, OverrideCloses;

  protected override async Task LoadAsync()
  {
    Settings = await Api.GetAsync<BookingSettings>(Venue.Path("booking-settings"));
    Horizon = Settings.HorizonDays;
    Cutoff = Settings.CutoffMinutesBeforeClose;
    Step = Settings.ArrivalStepMinutes;
    Hold = Settings.HoldMinutes;
    Grace = Settings.GraceMinutes;
    Party = Settings.PartyLimit;
    Policy = Settings.PolicyText;
    Cover = Settings.CoverImageUrl;
    ResetCoverFile();
    foreach (var day in Week)
    {
      var entry = Settings.WeeklyHours.FirstOrDefault(x => x.Day == day.Day);
      day.Enabled = entry is not null;
      if (entry != null)
      {
        day.Opens = entry.Hours.OpensAt;
        day.Closes = entry.Hours.ClosesAt;
      }
    }
    if (HoursOnly)
    {
      if (ExceptionDate == default)
      {
        ExceptionDate = DateOnly.FromDateTime(Venue.Local(DateTimeOffset.UtcNow));
      }
      await ReadException(ExceptionDate);
    }
  }

  private static string DayName(DayOfWeek day) => CultureInfo.CurrentUICulture.DateTimeFormat.GetDayName(day);

  private void SelectCover(InputFileChangeEventArgs args)
  {
    var file = args.File;
    CoverError = file.Size is <= 0 or > ArtistImageUpload.MaxBytes ? L["ImageTooLarge"].Value : null;
    CoverFile = CoverError == null ? file : null;
  }

  private void ResetCoverFile()
  {
    CoverFile = null;
    CoverError = null;
    CoverInputKey++;
  }

  private void RemoveCover()
  {
    Cover = null;
    ResetCoverFile();
  }

  private Task Save() => RunAsync(async () =>
  {
    var updated = Settings with
    {
      WeeklyHours = Week.Where(x => x.Enabled).Select(x => new WeeklyBookingHours(x.Day, new(x.Opens, x.Closes))).ToArray(),
      HorizonDays = Horizon,
      CutoffMinutesBeforeClose = Cutoff,
      ArrivalStepMinutes = Step,
      HoldMinutes = Hold,
      GraceMinutes = Grace,
      PartyLimit = Party,
      PolicyText = Policy?.Trim() ?? "",
      CoverImageUrl = string.IsNullOrWhiteSpace(Cover) ? null : Cover.Trim()
    };
    if (CoverFile is { } file)
    {
      try
      {
        using var form = new MultipartFormDataContent();
        form.Add(JsonContent.Create(updated), "settings");
        form.Add(new StreamContent(file.OpenReadStream(ArtistImageUpload.MaxBytes)), "image", "cover");
        Settings = await Api.SendAsync<BookingSettings>(HttpMethod.Put, Venue.Path("booking-settings/with-cover"), form);
      }
      catch (IOException)
      {
        throw new ClubApiException(HttpStatusCode.BadRequest, L["ImageUploadFailed"]);
      }
    }
    else
    {
      Settings = await Api.SendAsync<BookingSettings>(HttpMethod.Put, Venue.Path("booking-settings"), updated);
    }
    Cover = Settings.CoverImageUrl;
    ResetCoverFile();
  }, L["BkSaved"]);

  private Task SelectException(DateOnly day) => RunAsync(() => ReadException(day));

  private async Task ReadException(DateOnly day)
  {
    BookingException? value;
    try
    {
      value = await Api.GetAsync<BookingException>(Venue.Path($"booking-calendar/exceptions/{ServiceDateKey(day)}"));
    }
    catch (ClubApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
    {
      value = null;
    }
    ExceptionDate = day;
    Closed = value?.Closed ?? true;
    OverrideOpens = value?.OverrideHours?.OpensAt ?? new TimeOnly(18, 0);
    OverrideCloses = value?.OverrideHours?.ClosesAt ?? new TimeOnly(2, 0);
    Reason = value?.Reason;
    ExceptionVersion = value?.Version ?? 0;
  }

  private Task SaveException() => RunAsync(async () =>
  {
    var input = new BookingException(ExceptionDate, Closed, Closed ? null : new(OverrideOpens, OverrideCloses),
      Reason?.Trim() ?? "", ExceptionVersion);
    var saved = await Api.SendAsync<BookingException>(HttpMethod.Put, Venue.Path($"booking-calendar/exceptions/{ServiceDateKey(ExceptionDate)}"), input);
    ExceptionVersion = saved.Version;
  }, L["BkSaved"]);
}
