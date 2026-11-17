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
    IEnumerable<Guid>? artistIds = null)
  {
    if (endsAt == startsAt)
    {
      throw new DomainException("gig_time_invalid", "a gig cannot start and end at the same time");
    }

    var gig = new Gig(new GigId(Guid.NewGuid()), Guard.NotEmpty(venueId, nameof(venueId)), date, startsAt, endsAt)
    {
      Title = Guard.NotEmpty(title, nameof(title)).Trim()
    };

    gig.ReplaceLineup(artistIds);
    return gig;
  }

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

    Date = date;
    StartsAt = startsAt;
    EndsAt = endsAt;
  }

  public void Cancel() => IsCancelled = true;
}
