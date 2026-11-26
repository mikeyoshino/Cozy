namespace Cozy.Infrastructure.Features.Gigs;

using Cozy.Application.Features.Gigs;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Gigs;
using Cozy.Domain.Features.Promotions;

public sealed partial class ScheduleService
{
  private async Task<Gig> FindGig(Guid venueId, Guid id, CancellationToken ct) =>
    await gigRepository.Query().SingleOrDefaultAsync(g => g.Id == new GigId(id) && g.VenueId == venueId, ct) ?? throw Missing();

  private IQueryable<Gig> Following(Gig selected) =>
    gigRepository.Query().Where(g => g.VenueId == selected.VenueId && g.SeriesId == selected.SeriesId
      && g.OccurrenceDate >= selected.OccurrenceDate && g.Status == GigStatus.Published);

  public async Task<Result<IReadOnlyList<PerformanceVersion>>> Occurrences(Guid venueId, Guid gigId, CancellationToken ct)
  {
    if (!await access.HasPermissionAsync(caller.UserId, venueId, ClubPermission.ScheduleView, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var selected = await gigRepository.Query().AsNoTracking().SingleOrDefaultAsync(g => g.VenueId == venueId && g.Id == new GigId(gigId), ct);

    if (selected?.SeriesId == null || selected.Status != GigStatus.Published)
    {
      return ApiError.From(CommonErrorCode.NotFound);
    }

    var occurrences = await Following(selected).AsNoTracking().OrderBy(g => g.OccurrenceDate)
      .Select(g => new { g.Id, g.Version }).ToListAsync(ct);
    return occurrences.Select(g => new PerformanceVersion(g.Id.Value, g.Version)).ToArray();
  }

  public Task<Result<MutationResult>> Save(Guid venueId, Guid? gigId, PerformanceDetails input, Guid key, CancellationToken ct) =>
    Mutate(venueId, key, ClubPermission.SchedulePublish, new { Save = gigId, input }, async () =>
    {
      var venue = await venueRepository.Query().SingleAsync(v => v.Id == new VenueId(venueId), ct);
      var stage = input.StageId == venueId ? Gig.MainStageName : await venueStageRepository.Query()
        .Where(s => s.VenueId == venueId && s.Id == input.StageId).Select(s => s.Name).SingleOrDefaultAsync(ct) ?? throw Missing();
      CheckText(input.Title, 200);
      CheckText(input.CustomerMessage, 2000);
      CheckText(input.InternalNote, 2000);
      CheckImage(input.ImageUrl);
      CheckColor(input.Color);
      await CheckGenres(input.GenreIds, ct);

      if (input.ArtistIds is not { Count: > 0 } || input.Date.Year is < 1900 or > 9900)
      {
        throw Invalid("Select the artists and the performance date.");
      }

      var ids = input.ArtistIds.Select(a => new ArtistId(a)).Distinct().ToArray();

      if (await Catalog(venueId).CountAsync(a => ids.Contains(a.Id), ct) != ids.Length)
      {
        throw Missing();
      }

      var changed = new List<Gig>();
      void Details(Gig g) => g.SetDetails(input.StageId, stage, input.Title, input.ImageUrl, input.CustomerMessage,
        input.InternalNote, input.GenreIds, input.Color);
      if (!gigId.HasValue)
      {
        var last = input.RepeatThrough ?? input.Date;

        if (last < input.Date || last.DayNumber - input.Date.DayNumber > 366)
        {
          throw Invalid("Choose an end date within one year.");
        }

        var series = Guid.NewGuid();
        for (var day = input.Date; day <= last; day = day.AddDays(7))
        {
          var g = Gig.Schedule(venueId, day, input.StartsAt, input.EndsAt, input.ArtistIds, venue.TimeZoneId, input.StartsNextDay);
          Details(g);
          if (input.RepeatThrough.HasValue)
          {
            g.SetOccurrence(series, day);
          }

          gigRepository.Add(g);
          Audit(venueId, "performance.create", g.Id.Value, null, Row(g));
          changed.Add(g);
        }
      }
      else
      {
        var selected = await FindGig(venueId, gigId.Value, ct);
        CheckVersion(input.Version, selected.Version);
        if (selected.Status != GigStatus.Published)
        {
          throw Conflict("This performance cannot be edited.");
        }

        var delta = input.Date.DayNumber - selected.Date.DayNumber;
        var targets = input.ThisAndFollowing && selected.SeriesId.HasValue
          ? await Following(selected).ToListAsync(ct)
          : [selected];

        if (input.ThisAndFollowing)
        {
          var versions = targets.Select(g => new PerformanceVersion(g.Id.Value, g.Version)).ToHashSet();

          if (input.ExpectedOccurrences == null || !versions.SetEquals(input.ExpectedOccurrences))
          {
            throw Conflict("The performance series has changed. Reload it and try again.");
          }
        }
        var today = PerformanceTime.CalendarDate(clock.GetUtcNow(), venue.TimeZoneId);
        foreach (var g in targets)
        {
          if (g.CalendarStartDate < today)
          {
            throw Conflict("Past calendar dates are read-only.");
          }

          if (g.EndsAtUtc <= clock.GetUtcNow())
          {
            throw Conflict("The performance has ended.");
          }

          var before = Row(g);
          var targetDate = g.Date.AddDays(delta);
          var notify = !g.ArtistIds.SequenceEqual(input.ArtistIds) || g.Date != targetDate
            || g.StartsAt != input.StartsAt || g.EndsAt != input.EndsAt || g.StartsNextDay != input.StartsNextDay;
          g.SetTimes(targetDate, input.StartsAt, input.EndsAt, input.StartsNextDay, venue.TimeZoneId);
          g.ReplaceLineup(input.ArtistIds);
          Details(g);
          g.MarkEdited();
          if (notify)
          {
            await QueueFollowUps(g, false, ct);
          }

          Audit(venueId, "performance.edit", g.Id.Value, before, Row(g));
          changed.Add(g);
        }
      }
      return await CheckedIds(venueId, changed, venue.TimeZoneId, ct);
    }, ct);

  public Task<Result<MutationResult>> Cancel(Guid venueId, Guid gigId, int version, Guid key, CancellationToken ct) =>
    Mutate(venueId, key, ClubPermission.ScheduleCancel, new { Cancel = gigId, version }, async () =>
    {
      var g = await FindGig(venueId, gigId, ct);
      CheckVersion(version, g.Version);

      var zone = await venueRepository.Query().Where(v => v.Id == new VenueId(venueId)).Select(v => v.TimeZoneId).SingleAsync(ct);
      var now = clock.GetUtcNow();
      if (g.CalendarStartDate < PerformanceTime.CalendarDate(now, zone))
      {
        throw Conflict("Past calendar dates are read-only.");
      }

      if (g.Status != GigStatus.Published || g.EndsAtUtc <= now)
      {
        throw Conflict("This performance cannot be cancelled.");
      }

      var before = Row(g);
      g.Cancel();
      await QueueFollowUps(g, true, ct);
      Audit(venueId, "performance.cancel", gigId, before, Row(g));
      return [gigId];
    }, ct);

  public Task<Result<MutationResult>> Copy(Guid venueId, Guid gigId, CopyPerformance input, Guid key, CancellationToken ct) =>
    Mutate(venueId, key, ClubPermission.SchedulePublish, new { CopyPerformance = gigId, input }, async () =>
    {
      var original = await FindGig(venueId, gigId, ct);
      CheckVersion(input.Version, original.Version);
      if (original.Status is not (GigStatus.Published or GigStatus.Cancelled))
      {
        throw Conflict("An archived performance cannot be copied.");
      }

      var venue = await venueRepository.Query().SingleAsync(v => v.Id == new VenueId(venueId), ct);
      return await CheckedIds(venueId, [Clone(original, input.TargetDate, venue.TimeZoneId)], venue.TimeZoneId, ct);
    }, ct);

  public Task<Result<MutationResult>> CopyWeek(Guid venueId, CopyWeek input, Guid key, CancellationToken ct) =>
    Mutate(venueId, key, ClubPermission.SchedulePublish, new { CopyPerformancesForWeek = input }, async () =>
    {
      if (input.SourceWeek == input.TargetWeek || input.SourceWeek.DayOfWeek != DayOfWeek.Monday
          || input.TargetWeek.DayOfWeek != DayOfWeek.Monday)
      {
        throw Invalid("Choose Mondays in two different weeks.");
      }

      var nextWeek = input.SourceWeek.AddDays(7);
      var originals = await gigRepository.Query().Where(g => g.VenueId == venueId && g.Date >= input.SourceWeek
        && g.Date < nextWeek && g.Status == GigStatus.Published).OrderBy(g => g.StartsAtUtc).ToListAsync(ct);
      var venue = await venueRepository.Query().SingleAsync(v => v.Id == new VenueId(venueId), ct);
      var copies = originals.Select(g => Clone(g, input.TargetWeek.AddDays(g.Date.DayNumber - input.SourceWeek.DayNumber), venue.TimeZoneId)).ToArray();
      return await CheckedIds(venueId, copies, venue.TimeZoneId, ct);
    }, ct);

  private Gig Clone(Gig source, DateOnly day, string zone)
  {
    var g = Gig.Schedule(source.VenueId, day, source.StartsAt, source.EndsAt, source.ArtistIds, zone, source.StartsNextDay);
    g.SetDetails(source.StageId, source.StageName, source.Title, source.ImageUrl, source.CustomerMessage,
      source.InternalNote, source.GenreIds, source.Color);
    gigRepository.Add(g);
    Audit(g.VenueId, "performance.copy", g.Id.Value, new { SourceId = source.Id.Value }, Row(g));
    return g;
  }

  private async Task<Guid[]> CheckedIds(Guid venueId, IReadOnlyList<Gig> changes, string zone, CancellationToken ct)
  {
    var now = clock.GetUtcNow();
    var today = PerformanceTime.CalendarDate(now, zone);
    if (changes.Any(g => g.CalendarStartDate < today))
    {
      throw Conflict("Past calendar dates are read-only.");
    }

    if (changes.Any(g => g.EndsAtUtc <= now))
    {
      throw Conflict("The new time is in the past.");
    }

    if (await PerformanceConflicts.FindAsync(gigRepository, venueId, changes, ct) is string conflict)
    {
      throw Conflict(conflict);
    }

    return changes.Select(g => g.Id.Value).ToArray();
  }

  private async Task QueueFollowUps(Gig g, bool cancelled, CancellationToken ct)
  {
    var affected = await promotionReservationRepository.Query().Where(r => r.VenueId == g.VenueId && r.GigId == g.Id.Value
        && r.Status == ReservationStatus.Confirmed)
      .Select(r => new { ReservationId = r.Id, r.UserId }).ToListAsync(ct);
    var ticketTypes = await ticketTypeRepository.Query().Where(t => t.GigId == g.Id.Value).Select(t => t.Id).ToListAsync(ct);
    var typeIds = ticketTypes.Select(t => t.Value).ToArray();
    var affectedTickets = await ticketRepository.Query().Where(t => typeIds.Contains(t.TicketTypeId) && t.Status != TicketStatus.Void)
      .Select(t => new { ReservationId = t.Id, t.OwnerUserId }).ToListAsync(ct);
    var recipients = affected.Select(r => (r.ReservationId, r.UserId))
      .Concat(affectedTickets.Select(t => (t.ReservationId.Value, t.OwnerUserId)));
    foreach (var (reservationId, userId) in recipients)
    {
      performanceFollowUpRepository.Add(new PerformanceFollowUp
      {
        GigId = g.Id.Value,
        Version = g.Version,
        VenueId = g.VenueId,
        ReservationId = reservationId,
        UserId = userId,
        Kind = cancelled ? "CancellationReview" : "ScheduleChange",
        CreatedAt = clock.GetUtcNow()
      });
    }
  }
}
