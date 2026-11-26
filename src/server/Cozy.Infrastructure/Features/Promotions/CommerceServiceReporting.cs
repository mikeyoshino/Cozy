namespace Cozy.Infrastructure.Features.Promotions;

using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Promotions;

public sealed partial class CommerceService
{
  public async Task<TicketOption[]> AvailableTickets(Guid venue, CancellationToken ct)
  {
    var now = Now;
    var options = await commerceRepository.AvailableTicketsAsync(venue, now, ct);
    var typeIds = options.Select(t => new TicketTypeId(t.Id)).ToArray();
    var configured = await ticketTypeRepository.Query().Where(t => typeIds.Contains(t.Id) && t.BookingVersion > 0)
      .Select(t => t.Id).ToArrayAsync(ct);
    if (configured.Length == 0)
    {
      return options;
    }
    var site = Found(await venueRepository.FindAsync(v => v.Id == new VenueId(venue) && v.IsActive, ct));
    var rules = await Rules(venue, ct);
    var start = PerformanceTime.ServiceDate(now, site.TimeZoneId);
    var end = start.AddDays(rules.HorizonDays - 1);
    var days = await LoadDays(venue, start, end, now, ct);
    var remaining = days.Nights.Keys.SelectMany(d => ProjectNight(site, rules, days, d, null, now).Events)
      .SelectMany(e => e.Tiers).Where(t => t.Eligible).ToDictionary(t => t.TicketTypeId, t => t.CapacityRemaining);
    var configuredKeys = configured.Select(t => t.Value).ToHashSet();
    return options.Select(t => configuredKeys.Contains(t.Id) ? t with { Available = remaining.GetValueOrDefault(t.Id) } : t).ToArray();
  }

  public async Task<OfferTable[]> AvailableTables(Guid venue, CancellationToken ct)
  {
    if (!await venueRepository.Query().AnyAsync(v => v.Id == new VenueId(venue) && v.IsActive, ct))
    {
      return [];
    }

    var stock = await Stock(venue, Now, ct);
    return stock.Tables.Where(t => t.ServiceDate == null && !stock.Occupied.Contains(t.Id)).Select(t => new OfferTable(t.Id, t.TableCode,
      t.Zone, t.Capacity, t.Price, t.Price, t.StartsAt, t.EndsAt)).ToArray();
  }

  public async Task<BenefitInfo> FindBenefit(Guid venue, BenefitCode input, bool redeem, CancellationToken ct)
  {
    await Require(venue, ct, redeem ? ClubPermission.BenefitsRedeem : ClubPermission.BenefitsVerify);
    Check(!string.IsNullOrWhiteSpace(input.Code) && input.Code.Length <= 80, "code", "Enter the benefit code.");
    var code = input.Code.Trim().ToUpperInvariant();
    async Task<BenefitInfo> Lookup()
    {
      var item = Found(await (from benefit in bookingBenefitRepository.Query()
                              join booking in promotionReservationRepository.Query() on benefit.Id equals booking.Id
                              where booking.VenueId == venue && booking.Status == ReservationStatus.Confirmed && benefit.Code == code
                              select new { Benefit = benefit, booking.Name, booking.ServiceDate }).SingleOrDefaultAsync(ct));
      Check(item.ServiceDate == null || item.ServiceDate == input.ServiceDate,
        "serviceDate", "Select the service night printed on this group pass.", 409);
      var b = item.Benefit;
      var used = await redemptionRepository.FindByKeyAsync([b.Id], ct);
      var alreadyRedeemed = used != null;
      if (redeem && used == null)
      {
        var now = Now;
        Check(b.UseFrom <= now && now < b.UseUntil, "code", "The benefit cannot be redeemed at this time.", 409);
        used = new Redemption { Id = b.Id, StaffId = current.UserId, UsedAt = now };
        redemptionRepository.Add(used);
        Audit(venue, "benefit.redeemed", b.Id, null, new { used.StaffId, used.UsedAt });
      }
      return new BenefitInfo(b.Code, item.Name, b.Terms, b.UseFrom, b.UseUntil, used?.UsedAt, used?.StaffId, alreadyRedeemed);
    }

    return redeem ? await Write(venue, Lookup, ct) : await Lookup();
  }

  public async Task Track(Guid deal, EngagementInput input, CancellationToken ct)
  {
    Check(Enum.IsDefined(input.Kind) && input.EventId != Guid.Empty, "eventId", "Invalid offer engagement data.");
    string viewer = current.UserId != Guid.Empty ? $"user-{current.UserId:N}" :
      input.SessionId is Guid sid && sid != Guid.Empty ? $"session-{sid:N}" : throw new CommerceException("A session ID is required.", 422, "sessionId");
    var venue = await liveOfferRepository.Query().Where(x => x.Id == deal).Select(x => (Guid?)x.VenueId).SingleOrDefaultAsync(ct)
      ?? throw new CommerceException("Offer not found.", 404);
    var now = Now;
    var row = Found(await liveOfferRepository.Query().AsNoTracking().SingleOrDefaultAsync(x => x.Id == deal && !x.Ended && !x.Paused && x.EndsAt > now, ct));

    if (!await venueRepository.Query().AnyAsync(x => x.Id == new VenueId(venue) && x.IsActive, ct))
    {
      throw new CommerceException("Venue not found.", 404);
    }

    if (Terms(row.TermsJson).UseUntil <= now)
    {
      throw new CommerceException("The offer has ended.", 409);
    }

    bool click = input.Kind == EngagementKind.Click;
    await commerceRepository.RecordEngagementAsync(deal, input.EventId, viewer, click, now, ct);
  }

  public async Task<DealReport[]> Reports(Guid venue, DateTimeOffset? from, DateTimeOffset? until, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.ReportsView);
    var end = (until ?? Now).ToUniversalTime();
    var start = (from ?? end.AddDays(-30)).ToUniversalTime();
    Check(start < end, "from", "The report start must precede its end.");
    var reports = await liveOfferRepository.Query().AsNoTracking().Where(x => x.VenueId == venue).OrderByDescending(x => x.EndsAt)
      .Select(x => new
      {
        x.Id,
        x.TermsJson,
        Viewers = dealEngagementRepository.Query().Count(e => e.DealId == x.Id && !e.IsClick && e.OccurredAt >= start && e.OccurredAt < end),
        Clicks = dealEngagementRepository.Query().Count(e => e.DealId == x.Id && e.IsClick && e.OccurredAt >= start && e.OccurredAt < end),
        Confirmed = promotionReservationRepository.Query().Count(b => b.DealId == x.Id && b.Status == ReservationStatus.Confirmed &&
          b.ConfirmedAt >= start && b.ConfirmedAt < end),
        Redeemed = (from use in redemptionRepository.Query()
                    join booking in promotionReservationRepository.Query() on use.Id equals booking.Id
                    where booking.DealId == x.Id && use.UsedAt >= start && use.UsedAt < end
                    select use.Id).Count()
      }).ToListAsync(ct);
    return reports.Select(x => new DealReport(x.Id, Terms(x.TermsJson).Name, x.Viewers, x.Clicks, x.Confirmed, x.Redeemed)).ToArray();
  }
}
