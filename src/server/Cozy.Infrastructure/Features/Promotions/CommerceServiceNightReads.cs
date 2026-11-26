namespace Cozy.Infrastructure.Features.Promotions;

using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Promotions;
using Cozy.Infrastructure.Features.Venues;

public sealed partial class CommerceService
{
  private sealed record CatalogDays(Dictionary<DateOnly, BookingException> Exceptions, Dictionary<DateOnly, VenueBookingNight> Nights,
    Dictionary<Guid, FloorTable[]> Floors, ILookup<DateOnly?, TableSession> Sessions, HashSet<Guid> Occupied,
    ILookup<DateOnly, Gig> Gigs, ILookup<Guid, TicketType> Tiers, (LiveOffer Row, PromotionInput Terms)[] Deals,
    Dictionary<Guid, int> Claims, Dictionary<Guid, int> ExpiredTickets);

  private async Task<CatalogDays> LoadDays(Guid venue, DateOnly from, DateOnly to, DateTimeOffset now, CancellationToken ct)
  {
    var exceptions = await Catalog<BookingDateOverride>().Query().AsNoTracking().Where(x => x.VenueId == venue && x.ServiceDate >= from && x.ServiceDate <= to)
      .ToDictionaryAsync(x => x.ServiceDate, x => ReadJson<BookingException>(x.DetailsJson), ct);
    var nights = await Catalog<VenueBookingNight>().Query().AsNoTracking().Where(x => x.VenueId == venue && x.ServiceDate >= from && x.ServiceDate <= to)
      .ToDictionaryAsync(x => x.ServiceDate, ct);
    var revisions = nights.Values.Where(n => n.Published && n.PlanRevisionId.HasValue).Select(n => n.PlanRevisionId!.Value).Distinct().ToArray();
    Dictionary<Guid, FloorTable[]> floors = revisions.Length == 0 ? [] : await Catalog<VenueFloorRevision>().Query().AsNoTracking()
      .Where(x => x.VenueId == venue && revisions.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => ReadJson<FloorTable[]>(x.ObjectsJson), ct);
    TableSession[] sessions = revisions.Length == 0 ? [] : await tableSessionRepository.Query().AsNoTracking()
      .Where(t => t.VenueId == venue && t.ServiceDate >= from && t.ServiceDate <= to && t.PlanRevisionId.HasValue &&
        t.Basis != null && t.Deposit.HasValue && t.PhysicalTableId.HasValue && revisions.Contains(t.PlanRevisionId.Value))
      .ToArrayAsync(ct);
    var ids = sessions.Select(t => t.Id).ToArray();
    HashSet<Guid> occupied = ids.Length == 0 ? [] : await Occupied(venue, now).Where(r => r.InventoryId.HasValue && ids.Contains(r.InventoryId.Value))
      .Select(r => r.InventoryId!.Value).ToHashSetAsync(ct);
    var gigs = await gigRepository.Query().AsNoTracking().Where(g => g.VenueId == venue && g.Date >= from && g.Date <= to && g.Status == GigStatus.Published)
      .OrderBy(g => g.StartsAtUtc).ThenBy(g => g.Id).ToArrayAsync(ct);
    var gigIds = gigs.Where(g => nights.TryGetValue(g.Date, out var night) && night.Published && night.EnabledProducts.Contains(nameof(BookingProductKind.Tickets)))
      .Select(g => g.Id.Value).ToArray();
    TicketType[] tiers = gigIds.Length == 0 ? [] : await ticketTypeRepository.Query().AsNoTracking().Where(t => gigIds.Contains(t.GigId) && t.BookingVersion > 0)
      .OrderBy(t => t.Price).ThenBy(t => t.Id).ToArrayAsync(ct);
    var tierIds = tiers.Select(t => t.Id.Value).ToArray();
    var expiredBookings = promotionReservationRepository.Query().Where(b => b.VenueId == venue && b.Status == ReservationStatus.Held && b.ExpiresAt <= now);
    Dictionary<Guid, int> expired = tierIds.Length == 0 ? [] : await expiredBookings.Where(b => b.TicketTypeId.HasValue && tierIds.Contains(b.TicketTypeId.Value))
      .GroupBy(b => b.TicketTypeId!.Value).Select(g => new { Id = g.Key, Quantity = g.Sum(b => b.Quantity) }).ToDictionaryAsync(x => x.Id, x => x.Quantity, ct);
    if (tierIds.Length > 0)
    {
      var expiredLines = await (from line in Catalog<BookingLine>().Query()
                                join booking in expiredBookings on line.ReservationId equals booking.Id
                                where booking.ProductKind == "Tickets" && tierIds.Contains(line.SourceId)
                                group line by line.SourceId into g
                                select new { Id = g.Key, Quantity = g.Sum(l => l.Quantity) }).ToArrayAsync(ct);
      foreach (var line in expiredLines)
      {
        expired[line.Id] = expired.GetValueOrDefault(line.Id) + line.Quantity;
      }
    }
    LiveOffer[] offers = !nights.Values.Any(n => n.Published && n.EnabledProducts.Contains(nameof(BookingProductKind.Deal))) ? []
      : await liveOfferRepository.Query().AsNoTracking().Where(o => o.VenueId == venue && !o.Ended && o.EndsAt > now)
      .OrderBy(o => o.EndsAt).ThenBy(o => o.Id).ToArrayAsync(ct);
    var deals = offers.Select(o => (Row: o, Terms: Terms(o.TermsJson))).Where(o => o.Terms.Basis.HasValue).ToArray();
    var dealIds = deals.Select(o => o.Row.Id).ToArray();
    Dictionary<Guid, int> claims = dealIds.Length == 0 ? [] : await Occupied(venue, now).Where(r => r.DealId.HasValue && dealIds.Contains(r.DealId.Value)).GroupBy(r => r.DealId!.Value)
      .Select(g => new { Id = g.Key, Quantity = g.Sum(r => r.Quantity) }).ToDictionaryAsync(x => x.Id, x => x.Quantity, ct);
    return new(exceptions, nights, floors, sessions.ToLookup(t => t.ServiceDate), occupied, gigs.ToLookup(g => g.Date),
      tiers.ToLookup(t => t.GigId), deals, claims, expired);
  }

  public async Task<BookingCalendar> BookingCalendar(Guid venue, DateOnly? from, DateOnly? to, CancellationToken ct)
  {
    var site = Found(await venueRepository.FindAsync(x => x.Id == new VenueId(venue) && x.IsActive, ct));
    var now = Now;
    var rules = await Rules(venue, ct);
    var today = PerformanceTime.ServiceDate(now, site.TimeZoneId);
    var last = today.AddDays(rules.HorizonDays - 1);
    var start = from ?? today;
    if (to.HasValue)
    {
      Check(to >= start && to >= today, "to", "Choose an inclusive date range containing a current or future service date.");
    }
    start = start < today ? today : start;
    if (start > last)
    {
      return new(venue, site.TimeZoneId, today, last, null, []);
    }
    var end = to ?? start.AddDays(13);
    end = DateOnly.FromDayNumber(Math.Min(Math.Min(end.DayNumber, last.DayNumber), start.DayNumber + 30));
    var data = await LoadDays(venue, start, end, now, ct);
    var days = new List<BookingCalendarDay>();
    for (var date = start; date <= end; date = date.AddDays(1))
    {
      var options = ProjectNight(site, rules, data, date, null, now, summary: true);
      var prices = options.Tables.Where(t => t.Eligible && t.Money != null)
        .Select(t => new BookingStartingPrice(BookingProductKind.Table, t.Money!.PayNow, "THB"))
        .Concat(options.Events.SelectMany(e => e.Tiers).Where(t => t.Eligible).Select(t => new BookingStartingPrice(BookingProductKind.Tickets, t.UnitPrice, "THB")))
        .Concat(options.Deals.SelectMany(d => d.Sessions).Select(s => new BookingStartingPrice(BookingProductKind.Deal, s.Money.PayNow, "THB")))
        .OrderBy(p => p.Amount).ThenBy(p => p.Kind).ToArray();
      days.Add(new(date, options.State, options.NextSaleAt, options.Reason, data.Gigs[date].SelectMany(g => g.ArtistIds).Distinct().Count(),
        prices.Any(p => p.Kind == BookingProductKind.Table), prices.Any(p => p.Kind == BookingProductKind.Tickets),
        prices.Any(p => p.Kind == BookingProductKind.Deal), prices.FirstOrDefault()));
    }
    return new(venue, site.TimeZoneId, today, last, end < last ? end.AddDays(1) : null, days.ToArray());
  }

  public async Task<BookingOptions> BookingOptions(Guid venue, DateOnly serviceDate, int? partySize, CancellationToken ct)
  {
    var site = Found(await venueRepository.FindAsync(x => x.Id == new VenueId(venue) && x.IsActive, ct));
    var now = Now;
    var rules = await Rules(venue, ct);
    var today = PerformanceTime.ServiceDate(now, site.TimeZoneId);
    Check(serviceDate >= today && serviceDate < today.AddDays(rules.HorizonDays), "serviceDate", "Choose a night inside the booking horizon.");
    Check(partySize == null || partySize >= 1 && partySize <= rules.PartyLimit, "partySize", "Choose a party size within the venue limit.");
    var data = await LoadDays(venue, serviceDate, serviceDate, now, ct);
    return ProjectNight(site, rules, data, serviceDate, partySize, now);
  }

  private static DateTimeOffset[] EligibleArrivals(TableSession session, BookingSettings rules, DateOnly date, string zone,
    DateTimeOffset open, DateTimeOffset close, DateTimeOffset now, bool firstOnly = false)
  {
    var start = session.StartsAt > open ? session.StartsAt : open;
    var end = session.EndsAt < close ? session.EndsAt : close;
    if (session.AllowedArrivals != null)
    {
      var arrivals = session.AllowedArrivals.Select(t => NightInstant(date, t, zone)).Where(t => t >= start && t < end && t > now).Order();
      return firstOnly ? arrivals.Take(1).ToArray() : arrivals.ToArray();
    }
    var slots = new List<DateTimeOffset>();
    for (var at = start; at < end; at = at.AddMinutes(rules.ArrivalStepMinutes))
    {
      if (at > now)
      {
        if (firstOnly)
        {
          return [at];
        }
        slots.Add(at);
      }
    }
    return slots.ToArray();
  }

  private static BookingMoney TableMoney(BookingPriceBasis basis, decimal amount, decimal deposit)
    => new("THB", basis, amount, deposit, 0, deposit, amount - deposit);

  private sealed record SaleState(BookingDayState State, string? Reason = null, DateTimeOffset? Next = null);
  private static SaleState Sales(DateTimeOffset now, bool paused, int remaining, DateTimeOffset? from, DateTimeOffset? until)
  {
    if (remaining <= 0)
    {
      return new(BookingDayState.SoldOut, "SoldOut");
    }
    if (paused)
    {
      return new(BookingDayState.SalesPaused, "SalesPaused");
    }
    if (until <= now)
    {
      return new(BookingDayState.Cutoff, "SaleEnded");
    }
    return from > now ? new(BookingDayState.Upcoming, "Upcoming", from) : new(BookingDayState.Open);
  }

  private static SaleState AggregateDay(List<SaleState> states)
  {
    foreach (var kind in new[] { BookingDayState.Open, BookingDayState.Upcoming, BookingDayState.SalesPaused, BookingDayState.Cutoff, BookingDayState.SoldOut })
    {
      var first = states.Where(s => s.State == kind).OrderBy(s => s.Next).FirstOrDefault();
      if (first != null)
      {
        return first;
      }
    }
    return new(BookingDayState.Unpublished, "NoConfiguredProducts");
  }

  private static BookingOptions ProjectNight(Venue venue, BookingSettings rules, CatalogDays data, DateOnly date, int? partySize, DateTimeOffset now,
    bool summary = false)
  {
    var night = data.Nights.GetValueOrDefault(date);
    var exception = data.Exceptions.GetValueOrDefault(date);
    var hours = EffectiveHours(rules, exception, date);
    var zone = venue.TimeZoneId;
    var range = hours == null ? default : HoursRange(date, hours, zone);
    SaleState? blocked = hours == null && (rules.Version > 0 || exception?.Closed == true) ? new(BookingDayState.Closed, string.IsNullOrWhiteSpace(exception?.Reason) ? "Closed" : exception.Reason) :
      night?.Published != true ? new(BookingDayState.Unpublished, "Unpublished") :
      hours == null || now >= range.End.AddMinutes(-rules.CutoffMinutesBeforeClose) ? new(BookingDayState.Cutoff, "Cutoff") : null;
    var revision = night?.Published == true ? night.PlanRevisionId : null;
    var layouts = revision is Guid key ? data.Floors.GetValueOrDefault(key) ?? [] : [];
    var floor = layouts.Where(f => f.ObjectId.HasValue).Select(f => new BookingFloorObject(f.ObjectId!.Value, f.Kind, f.Label,
      f.Left, f.Top, f.Width, f.Height, f.TableId)).ToArray();
    var sessions = data.Sessions[date].Where(s => s.PhysicalTableId.HasValue && s.PlanRevisionId == revision)
      .ToDictionary(s => s.PhysicalTableId!.Value);
    var acts = data.Gigs[date].ToDictionary(g => g.Id.Value);
    var states = new List<SaleState>();
    var tables = new List<BookingTableOption>();
    var events = new List<BookingEventOption>();
    var deals = new List<BookingDealOption>();
    var eligible = new Dictionary<Guid, (TableSession Session, SaleState State, DateTimeOffset[] Slots)>();
    var products = night?.Published == true ? night.EnabledProducts : [];
    var prefix = $"{night?.Version}-{rules.Version}-{exception?.Version ?? 0}";
    foreach (var obj in floor.Where(f => f.TableId.HasValue))
    {
      var table = obj.TableId!.Value;
      if (!sessions.TryGetValue(table, out var session))
      {
        tables.Add(new(table, null, obj.Label, "", 0, false, "NoSession", [], null, null));
        continue;
      }
      var slots = hours == null ? [] : EligibleArrivals(session, rules, date, zone, range.Start, range.End, now,
        firstOnly: summary && !products.Contains(nameof(BookingProductKind.Deal)));
      var state = Sales(now, !session.OnSale, data.Occupied.Contains(session.Id) ? 0 : 1, session.SaleFrom, session.SaleUntil);
      if (session.GigId.HasValue && !acts.ContainsKey(session.GigId.Value))
      {
        state = new(BookingDayState.SalesPaused, "PerformanceUnavailable");
      }
      else if (slots.Length == 0 && state.State != BookingDayState.SoldOut)
      {
        state = new(BookingDayState.Cutoff, "NoArrivals");
      }
      if (products.Contains(nameof(BookingProductKind.Deal)))
      {
        eligible[session.Id] = (session, state, slots);
      }
      bool enabled = products.Contains(nameof(BookingProductKind.Table));
      if (enabled)
      {
        states.Add(state);
      }
      var reason = blocked?.Reason ?? (!enabled ? "ProductDisabled" : state.Reason ?? (partySize > session.Capacity ? "PartyTooLarge" : null));
      tables.Add(new(table, session.Id, session.TableCode, session.Zone, session.Capacity, reason == null, reason,
        reason == null ? slots : [], TableMoney(Enum.Parse<BookingPriceBasis>(session.Basis!), session.Price, session.Deposit!.Value),
        summary ? null : $"{prefix}-{session.Id:N}-{session.Version}"));
    }

    if (products.Contains(nameof(BookingProductKind.Tickets)))
    {
      foreach (var gig in acts.Values)
      {
        var tiers = new List<BookingTicketTier>();
        foreach (var tier in data.Tiers[gig.Id.Value])
        {
          var remaining = tier.Remaining + data.ExpiredTickets.GetValueOrDefault(tier.Id.Value);
          var state = Sales(now, !TicketType.SalesOpenAt(now), remaining, tier.SaleFrom, tier.SaleUntil);
          states.Add(state);
          var reason = blocked?.Reason ?? state.Reason;
          tiers.Add(new(tier.Id.Value, tier.Name, tier.Zone!, remaining, tier.MaxPerBooking!.Value, tier.Price,
            $"{prefix}-{tier.Id.Value:N}-{gig.Version}-{tier.BookingVersion}", reason == null, reason));
        }
        if (tiers.Count > 0)
        {
          events.Add(new(gig.Id.Value, gig.Title, gig.StartsAtUtc, gig.EndsAtUtc, tiers.ToArray()));
        }
      }
    }

    if (products.Contains(nameof(BookingProductKind.Deal)))
    {
      foreach (var (offer, terms) in data.Deals)
      {
        var choices = new List<BookingDealSession>();
        var dealStates = new List<SaleState>();
        int? left = offer.Quota.HasValue ? Math.Max(0, offer.Quota.Value - data.Claims.GetValueOrDefault(offer.Id)) : null;
        var ends = offer.EndsAt < terms.ClaimUntil ? offer.EndsAt : terms.ClaimUntil;
        foreach (var (session, tableState, slots) in eligible.Values.Where(x => Matches(x.Session, terms)))
        {
          var arrivals = DealArrivals(slots, terms, date, zone);
          var state = Sales(now, offer.Paused || !session.OnSale, left ?? 1, terms.ClaimFrom, ends);
          if (tableState.State == BookingDayState.Upcoming && state.State is BookingDayState.Upcoming or BookingDayState.Open)
          {
            state = tableState.Next > state.Next || state.Next == null ? tableState : state;
          }
          else if (tableState.State != BookingDayState.Open && tableState.State != BookingDayState.Upcoming)
          {
            state = tableState;
          }
          if (arrivals.Length == 0 && state.State != BookingDayState.SoldOut)
          {
            state = new(BookingDayState.Cutoff, "NoEligibleDealArrivals");
          }
          states.Add(state);
          dealStates.Add(state);
          if (blocked == null && state.State == BookingDayState.Open && !(partySize > terms.MaxPartySize) && !(partySize > session.Capacity))
          {
            choices.Add(new(session.Id, arrivals, TableMoney(terms.Basis!.Value, terms.BasisAmount!.Value, terms.Deposit!.Value),
              $"{prefix}-{session.Id:N}-{session.Version}-{offer.Id:N}-{offer.Version}"));
          }
        }
        if (dealStates.Count > 0)
        {
          var availability = blocked ?? AggregateDay(dealStates);
          deals.Add(new(offer.Id, terms.Name, terms.Terms, terms.ClaimFrom, ends, terms.UseFrom, terms.UseUntil, left,
            terms.Inclusions ?? [], terms.MaxPartySize, choices.ToArray(),
            choices.Count > 0 ? null : availability.Reason ?? "PartyTooLarge", availability.Next));
        }
      }
    }
    var result = blocked ?? AggregateDay(states);
    return new(venue.Id.Value, date, zone, result.State, result.Reason, result.Next, revision, floor, tables.ToArray(), events.ToArray(),
      deals.ToArray(), rules.PolicyVersion, rules.PolicyText, rules.PartyLimit, rules.HoldMinutes);
  }

  private static DateTimeOffset[] DealArrivals(DateTimeOffset[] slots, PromotionInput terms, DateOnly date, string zone)
  {
    var by = terms.ArrivalBy is TimeOnly limit ? NightInstant(date, limit, zone) : DateTimeOffset.MaxValue;
    return slots.Where(a => a >= terms.UseFrom && a < terms.UseUntil && a <= by).ToArray();
  }
}
