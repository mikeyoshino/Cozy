namespace Cozy.Domain.Features.Gigs;

using Cozy.Domain.Common;

public readonly record struct GigId(Guid Value);

/// <summary>One booking: a lineup of artists playing a venue on a date (the venue schedule row).</summary>
public sealed class Gig : AggregateRoot<GigId>
{
  private Gig() : base(default) => Title = null!;

  private Gig(GigId id, Guid venueId, DateOnly date, TimeOnly startsAt, TimeOnly endsAt) : base(id)
  {
    VenueId = venueId;
    Date = date;
    StartsAt = startsAt;
    EndsAt = endsAt;
    Title = null!;
  }

  public Guid VenueId { get; private set; }

  public const string MainStageName = "Main stage";

  public Guid StageId { get; private set; }
  public string StageName { get; private set; } = MainStageName;
  public GigStatus Status { get; private set; } = GigStatus.Published;
  public int Version { get; private set; } = 1;
  public DateTimeOffset StartsAtUtc { get; private set; }
  public DateTimeOffset EndsAtUtc { get; private set; }
  public bool StartsNextDay { get; private set; }
  public DateOnly CalendarStartDate => Date.AddDays(StartsNextDay ? 1 : 0);
  public Guid? SeriesId { get; private set; }
  public DateOnly? OccurrenceDate { get; private set; }
  public string? Color { get; private set; }
  public string? ImageUrl { get; private set; }
  public string? CustomerMessage { get; private set; }
  public string? InternalNote { get; private set; }
  public List<Guid> GenreIds { get; private set; } = [];

  public DateOnly Date { get; private set; }

  public TimeOnly StartsAt { get; private set; }

  public TimeOnly EndsAt { get; private set; }

  public string Title { get; private set; }

  /// <summary>True when the set runs past midnight (e.g. 22:00 → 01:00), which is the normal case.</summary>
  public bool EndsNextDay => EndsAt <= StartsAt;

  public List<Guid> ArtistIds { get; private set; } = [];

  public bool IsCancelled { get; private set; }

  public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

  public static Gig Schedule(
    Guid venueId,
    DateOnly date,
    TimeOnly startsAt,
    TimeOnly endsAt,
    string title,
    IEnumerable<Guid>? artistIds = null,
    string zoneId = PerformanceTime.Bangkok)
  {
    var gig = Schedule(venueId, date, startsAt, endsAt, artistIds, zoneId);
    gig.Title = Guard.NotEmpty(title, nameof(title)).Trim();
    return gig;
  }

  public static Gig Schedule(Guid venueId, DateOnly date, TimeOnly start, TimeOnly end,
    IEnumerable<Guid>? artists, string zoneId, bool startsNextDay = false)
  {
    var gig = new Gig(new GigId(Guid.NewGuid()), Guard.NotEmpty(venueId, nameof(venueId)), date, start, end)
    { StageId = venueId, Title = string.Empty };
    gig.ReplaceLineup(artists);
    gig.SetTimes(date, start, end, startsNextDay, zoneId);
    return gig;
  }

  public void SetDetails(Guid stageId, string stageName, string? title, string? image, string? message,
    string? note, IEnumerable<Guid>? genres, string? color = null)
  {
    StageId = Guard.NotEmpty(stageId, nameof(stageId));
    StageName = stageName;
    Title = title?.Trim() ?? string.Empty;
    ImageUrl = string.IsNullOrWhiteSpace(image) ? null : image.Trim();
    Color = color;
    CustomerMessage = message?.Trim();
    InternalNote = note?.Trim();
    GenreIds = genres?.Distinct().ToList() ?? [];
  }

  public void SetOccurrence(Guid seriesId, DateOnly occurrence)
  {
    SeriesId = seriesId;
    OccurrenceDate = occurrence;
  }

  public void SetTimes(DateOnly date, TimeOnly start, TimeOnly end, bool startsNextDay, string zoneId)
  {
    if (start == end)
    {
      throw new DomainException("gig_time_invalid", "Start and end times must differ.");
    }

    Date = date;
    StartsAt = start;
    EndsAt = end;
    StartsNextDay = startsNextDay;
    var startDate = date.AddDays(startsNextDay ? 1 : 0);
    StartsAtUtc = PerformanceTime.Instant(startDate, start, zoneId);
    EndsAtUtc = PerformanceTime.Instant(startDate.AddDays(end < start ? 1 : 0), end, zoneId);
  }

  public void MarkEdited() => Version++;

  public void ReplaceLineup(IEnumerable<Guid>? artistIds)
  {
    ArtistIds = (artistIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();

    if (ArtistIds.Count == 0)
    {
      throw new DomainException("gig_lineup_required", "a gig needs at least one artist");
    }
  }

  public void Reschedule(DateOnly date, TimeOnly startsAt, TimeOnly endsAt)
  {
    if (endsAt == startsAt)
    {
      throw new DomainException("gig_time_invalid", "a gig cannot start and end at the same time");
    }

    SetTimes(date, startsAt, endsAt, false, PerformanceTime.Bangkok);
    MarkEdited();
  }

  public void Cancel()
  {
    if (IsCancelled)
    {
      return;
    }

    Status = GigStatus.Cancelled;
    IsCancelled = true;
    Version++;
  }
}
