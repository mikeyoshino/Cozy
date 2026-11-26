namespace Cozy.Club.Web.Components.Pages.Schedule;

using System.Globalization;
using Cozy.Club.Web.Components.UI.Forms;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Gigs;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

public partial class PerformanceCalendar
{
  [Inject] private IStringLocalizer<CalendarResource> L { get; set; } = default!;
  [Inject] private IJSRuntime Js { get; set; } = default!;

  private CalendarView? Data;
  private DateOnly Anchor, CopyFrom, CopyTo, CopyDate, RepeatThrough;
  private bool Month = true;
  private bool ShowEditor, OpenDialogAfterRender, NextDay, Following, Recurring, Attempted, ConfirmRemoval;
  private ElementReference Dialog;
  private string? DateValue, StartValue, MinutesValue, StageValue, ColorOverride;
  private IReadOnlyList<Guid> Artists = [];
  private List<Guid> Genres = [];
  private string? Title, ImageUrl, Message, Note, NewStage;
  private CalendarPerformance? Editing;
  private CancellationFollowUp[]? FollowUps;
  private PerformanceVersion[]? Occurrences;

  private bool CanSchedule => Venue.Has(ClubPermission.SchedulePublish);
  private bool EditableShow => Editing is { Status: "Published" } show && StartDay(show) >= Today;
  private bool CanEdit => CanSchedule && (Editing == null || EditableShow);
  private bool CanCancel => EditableShow && Venue.Has(ClubPermission.ScheduleCancel);
  private Timer? dayTimer;
  private DateOnly displayedToday;
  private DateOnly MinServiceDate(bool startsNextDay) => startsNextDay ? Today.AddDays(-1) : Today;

  private DateOnly Today => DateOnly.FromDateTime(Venue.Local(DateTimeOffset.UtcNow));
  private DateOnly PeriodStart => Month ? new(Anchor.Year, Anchor.Month, 1) : Monday(Anchor);
  private DateOnly PeriodEnd => Month ? PeriodStart.AddMonths(1).AddDays(-1) : PeriodStart.AddDays(6);
  private DateOnly GridStart => Monday(PeriodStart);
  private DateOnly GridEnd => Monday(PeriodEnd).AddDays(6);
  private IEnumerable<DateOnly> Days => Enumerable.Range(0, GridEnd.DayNumber - GridStart.DayNumber + 1).Select(GridStart.AddDays);
  private IEnumerable<CalendarPerformance> PeriodShows => Data!.Performances.Where(g => StartDay(g) >= PeriodStart && StartDay(g) <= PeriodEnd);
  private IEnumerable<CalendarPerformance> Cancelled => PeriodShows.Where(g => g.Status == "Cancelled");
  private IEnumerable<CalendarPerformance> Archived => PeriodShows.Where(g => g.Status == "Archived");
  private string PeriodLabel => Month ? Anchor.ToString("Y") : L["WeekRange", PeriodStart.ToString("d"), PeriodEnd.ToString("d")];
  private static DateOnly Monday(DateOnly date) => date.AddDays(-((int)date.DayOfWeek + 6) % 7);
  private static DateOnly StartDay(CalendarPerformance g) => g.Date.AddDays(g.StartsNextDay ? 1 : 0);
  private static int Duration(CalendarPerformance g) => (int)(g.EndsAt - g.StartsAt).TotalMinutes;
  private static string IsoDate(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
  private static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
  private IEnumerable<CalendarPerformance> ShowsOn(DateOnly day) => Data!.Performances
    .Where(g => g.Status is "Published" or "Ended" && StartDay(g) == day).OrderBy(g => g.StartsAt);
  private string Lineup(CalendarPerformance g) => string.Join(", ", g.ArtistIds.Select(id => Artist(id)?.Name ?? L["Artist"].Value));
  private CatalogArtist? Artist(Guid id) => Data!.Artists.FirstOrDefault(a => a.Id == id);
  private string ColorFor(IReadOnlyList<Guid> artists, string? custom)
  {
    var first = artists.FirstOrDefault();
    return ArtistColors.For(first, custom ?? Artist(first)?.Color);
  }
  private static string CardStyle(string color) => $"--show-color:{color};--show-ink:{ArtistColors.Ink(color)}";
  private string EditorColor => ColorFor(Artists, ColorOverride);
  private string CardDescription(CalendarPerformance g) => L["ShowDescription", Lineup(g), StartDay(g).ToString("D"),
    Time(g.StartsAt), Duration(g), StageName(g.StageId, g.StageName), L[g.Status]];
  private string StageName(Guid id, string name) => id == Venue.Id ? L["MainStage"] : name;
  private CozySelectOption[] StageOptions => Data!.Stages.Select(s => new CozySelectOption(s.Id.ToString(), StageName(s.Id, s.Name))).ToArray();
  private Guid StageId => Guid.TryParse(StageValue, out var value) ? value : Guid.Empty;
  private DateOnly? ServiceDay => DateOnly.TryParseExact(DateValue, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
    && day.Year is >= 1900 and <= 9900 ? day : null;
  private TimeOnly? StartsAt => CozyShowTimeInput.ReadTime(StartValue);
  private int? Minutes => int.TryParse(MinutesValue, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) && minutes is >= 1 and <= 1439 ? minutes : null;
  private DateTime? EditorStart => ServiceDay?.AddDays(NextDay ? 1 : 0).ToDateTime(StartsAt ?? default);
  private DateTime? EditorEnd => StartsAt.HasValue && Minutes.HasValue ? EditorStart?.AddMinutes(Minutes.Value) : null;
  private string? ArtistError => Attempted && Artists.Count == 0 ? L["SelectArtist"].Value : null;
  private bool PastStart => ServiceDay < MinServiceDate(NextDay);
  private string? DateError => !Attempted ? null : ServiceDay == null ? L["ValidDate"].Value : PastStart ? L["PastDayHint"].Value : null;
  private string? StartError => Attempted && StartsAt == null ? L["ValidStart"].Value : null;
  private string? MinutesError => Attempted && Minutes == null ? L["ValidDuration"].Value : null;
  private string? RepeatError => Recurring && ServiceDay.HasValue && (RepeatThrough < ServiceDay || RepeatThrough.DayNumber - ServiceDay.Value.DayNumber > 366)
    ? L["ValidRepeat"].Value : null;
  private string? ImageError => !string.IsNullOrWhiteSpace(ImageUrl) && (!Uri.TryCreate(ImageUrl, UriKind.Absolute, out var uri)
    || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) ? L["ValidImage"].Value : null;
  private string? OverlapError
  {
    get
    {
      if (EditorStart is not { } start || EditorEnd is not { } end)
      {
        return null;
      }

      foreach (var show in Data!.Performances)
      {
        if (show.Status is "Cancelled" or "Archived" || show.Id == Editing?.Id
          || (Following && Occurrences?.Any(item => item.Id == show.Id) == true)
          || (show.StageId != StageId && !show.ArtistIds.Intersect(Artists).Any()))
        {
          continue;
        }

        var otherStart = StartDay(show).ToDateTime(show.StartsAt);
        if (start < otherStart.AddMinutes(Duration(show)) && otherStart < end)
        {
          return L[show.StageId == StageId ? "StageOverlap" : "ArtistOverlap", Lineup(show), otherStart.ToString("g")];
        }
      }
      return null;
    }
  }
  private string? PreviewImage => string.IsNullOrWhiteSpace(ImageUrl) ? Artist(Artists.FirstOrDefault())?.ImageUrl : ImageUrl;
  private string PreviewGenres => string.Join(", ", Data!.Genres.Where(g => Genres.Count > 0
    ? Genres.Contains(g.Id) : Artists.Any(id => Artist(id)?.GenreIds.Contains(g.Id) == true)).Select(g => g.Name));
  private string PreviewTitle => string.IsNullOrWhiteSpace(Title)
    ? string.Join(", ", Artists.Select(id => Artist(id)?.Name ?? L["Artist"].Value)) : Title;

  protected override Task OnInitializedAsync()
  {
    Anchor = Today;
    CopyTo = Monday(Anchor);
    CopyFrom = CopyTo.AddDays(-7);
    return Reload();
  }

  protected override async Task OnAfterRenderAsync(bool firstRender)
  {
    if (firstRender)
    {
      displayedToday = Today;
      var minute = TimeSpan.FromMinutes(1);
      var untilNextMinute = TimeSpan.FromTicks(minute.Ticks - DateTime.UtcNow.Ticks % minute.Ticks);
      dayTimer = new Timer(_ => InvokeAsync(RefreshDay), null, untilNextMinute, minute);
    }

    if (OpenDialogAfterRender)
    {
      OpenDialogAfterRender = false;
      await Js.InvokeVoidAsync("cozyDialog.open", Dialog);
    }
  }

  private void RefreshDay()
  {
    if (Today != displayedToday)
    {
      displayedToday = Today;
      StateHasChanged();
    }
  }

  public void Dispose() => dayTimer?.Dispose();

  private Task Reload()
  {
    // Bound manually entered dates before expanding the grid to full weeks.
    Anchor = Anchor.Year < 1900 ? new(1900, 1, 1) : Anchor.Year > 9900 ? new(9900, 12, 31) : Anchor;
    return Run(Load);
  }
  private async Task Load()
  {
    // Include overnight performances on both sides of the visible dates for collision checks.
    Data = await Api.GetAsync<CalendarView>(Venue.Path(FormattableString.Invariant(
      $"performances?from={GridStart.AddDays(-2):yyyy-MM-dd}&to={GridEnd.AddDays(2):yyyy-MM-dd}")));
    if (ShowEditor)
    {
      await Close();
    }
  }

  private Task Move(int direction)
  {
    Anchor = Month ? Anchor.AddMonths(direction) : Anchor.AddDays(direction * 7);
    return Reload();
  }

  private Task SwitchWeekView(bool week)
  {
    Month = !week;
    return Reload();
  }

  private Task GoToToday()
  {
    Anchor = Today;
    return Reload();
  }

  private async Task Close()
  {
    await Js.InvokeVoidAsync("cozyDialog.close", Dialog);
    Editing = null;
    ShowEditor = false;
    ClearFeedback();
  }

  private void Open(DateOnly day, CalendarPerformance? gig = null)
  {
    if (gig == null && day < Today)
    {
      return;
    }

    ClearFeedback();
    Editing = gig;
    FollowUps = null;
    Occurrences = null;
    DateValue = IsoDate(gig?.Date ?? day);
    StartValue = gig == null ? "20:00" : Time(gig.StartsAt);
    MinutesValue = (gig == null ? 60 : Duration(gig)).ToString(CultureInfo.InvariantCulture);
    Artists = gig?.ArtistIds ?? [];
    Genres = gig?.GenreIds.ToList() ?? [];
    StageValue = (gig?.StageId ?? Venue.Id).ToString();
    ColorOverride = gig?.Color;
    Title = gig?.Title;
    ImageUrl = gig?.ImageUrl;
    Message = gig?.CustomerMessage;
    Note = gig?.InternalNote;
    NextDay = gig?.StartsNextDay ?? false;
    Attempted = ConfirmRemoval = Recurring = Following = false;
    RepeatThrough = day.AddDays(28);
    CopyDate = day.AddDays(7) < Today ? Today : day.AddDays(7);
    ShowEditor = OpenDialogAfterRender = true;
  }

  private async Task Save()
  {
    Attempted = true;
    if (!CanEdit || Artists.Count == 0 || ServiceDay is not { } day || StartsAt is not { } starts
      || PastStart || EditorEnd is not { } ends || StageId == Guid.Empty || RepeatError != null || ImageError != null || OverlapError != null
      || (Following && Occurrences == null))
    {
      return;
    }

    var details = new PerformanceDetails(day, starts, TimeOnly.FromDateTime(ends), StageId, Artists, Title, ImageUrl, Message, Note, Genres,
      NextDay, Recurring ? RepeatThrough : null, Editing?.Version ?? 0, Following, Occurrences, Color: ColorOverride);
    await Change(Editing == null ? HttpMethod.Post : HttpMethod.Put, Editing == null ? "performances" : $"performances/{Editing.Id}",
      details, L["Saved"], async () => { Anchor = day.AddDays(NextDay ? 1 : 0); await Load(); });
  }

  private Task Cancel()
  {
    if (!ConfirmRemoval || !CanCancel || Editing == null)
    {
      return Task.CompletedTask;
    }
    return Change(HttpMethod.Post, $"performances/{Editing.Id}/cancel?version={Editing.Version}", null, L["CancelledNotice"], Load);
  }

  private Task LoadFollowUps() => Run(async () =>
    FollowUps = await Api.GetAsync<CancellationFollowUp[]>(Venue.Path($"performances/{Editing!.Id}/follow-ups")));

  private Task LoadOccurrences()
  {
    Occurrences = null;
    return Following ? Run(async () =>
      Occurrences = await Api.GetAsync<PerformanceVersion[]>(Venue.Path($"performances/{Editing!.Id}/occurrences"))) : Task.CompletedTask;
  }

  private Task Copy() => Change(HttpMethod.Post, $"performances/{Editing!.Id}/copy", new CopyPerformance(CopyDate, Editing.Version),
    L["Copied"], async () => { Anchor = CopyDate; await Load(); });
  private Task CloneWeek() => Change(HttpMethod.Post, "performances/copy-week", new CopyWeek(Monday(CopyFrom), Monday(CopyTo)),
    L["WeekCopied"], async () => { Anchor = CopyTo; await Load(); });
  private Task CreateStage() => Change(HttpMethod.Post, "stages", new AddStage(NewStage!), L["StageAdded"],
    async () => { NewStage = ""; await Load(); });
}

