namespace Cozy.Infrastructure.Features.Promotions;

using System.Text.Json;
using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Promotions;
using Cozy.Contracts.Features.Bookings;
using Cozy.Infrastructure.Features.Venues;

public sealed partial class CommerceService
{
  private sealed record VenueStock(List<TableSession> Tables, HashSet<Guid> Occupied, List<TicketType> Tickets,
    Dictionary<Guid, int> Claimed, Dictionary<Guid, int> ExpiredTickets);

  private async Task<VenueStock> Stock(Guid venue, DateTimeOffset now, CancellationToken ct)
    => (await StockForVenues([venue], now, ct))[venue];

  private async Task<Dictionary<Guid, VenueStock>> StockForVenues(Guid[] venues, DateTimeOffset now, CancellationToken ct)
  {
    var performances = await gigRepository.Query().AsNoTracking().Where(g => venues.Contains(g.VenueId) && g.Status == GigStatus.Published &&
      g.EndsAtUtc > now).Select(g => new { g.Id, g.VenueId }).ToArrayAsync(ct);
    var gigVenues = performances.ToDictionary(g => g.Id.Value, g => g.VenueId);
    var gigs = gigVenues.Keys.ToArray();
    var tables = await tableSessionRepository.Query().AsNoTracking().Where(t => venues.Contains(t.VenueId) && t.OnSale &&
      t.EndsAt > now && (t.GigId == null || gigs.Contains(t.GigId.Value))).OrderBy(t => t.TableCode).ToListAsync(ct);
    var bookings = promotionReservationRepository.Query().Where(x => venues.Contains(x.VenueId));
    var liveBookings = bookings.Where(x => x.Status == ReservationStatus.Confirmed || x.Status == ReservationStatus.Held && x.ExpiresAt > now);
    var occupied = await liveBookings.Where(x => x.InventoryId.HasValue).Select(x => x.InventoryId!.Value).ToListAsync(ct);
    var claimed = await liveBookings.Where(x => x.DealId.HasValue)
      .GroupBy(x => x.DealId!.Value).Select(g => new { Id = g.Key, Qty = g.Sum(x => x.Quantity) }).ToDictionaryAsync(x => x.Id, x => x.Qty, ct);
    var tickets = TicketType.SalesOpenAt(now)
      ? await ticketTypeRepository.Query().AsNoTracking().Where(t => gigs.Contains(t.GigId)).ToListAsync(ct)
      : [];
    var expired = await bookings.Where(x => x.Status == ReservationStatus.Held && x.ExpiresAt <= now && x.TicketTypeId != null)
      .GroupBy(x => x.TicketTypeId!.Value).Select(g => new { Id = g.Key, Qty = g.Sum(x => x.Quantity) }).ToDictionaryAsync(x => x.Id, x => x.Qty, ct);
    var unavailable = occupied.ToHashSet();
    var tablesByVenue = tables.ToLookup(x => x.VenueId);
    var ticketsByVenue = tickets.ToLookup(x => gigVenues[x.GigId]);
    return venues.ToDictionary(id => id, id => new VenueStock(tablesByVenue[id].ToList(), unavailable,
      ticketsByVenue[id].ToList(), claimed, expired));
  }

  private static bool Matches(TableSession t, PromotionInput p)
    => p.TicketTypeId == null && (p.Basis.HasValue == t.ServiceDate.HasValue) &&
       (p.EligibleTableIds is not { Length: > 0 } || t.PhysicalTableId.HasValue && p.EligibleTableIds.Contains(t.PhysicalTableId.Value)) &&
       (p.GigId == null || t.GigId == p.GigId) &&
       (string.IsNullOrWhiteSpace(p.TableCode) || t.TableCode == p.TableCode) &&
       (string.IsNullOrWhiteSpace(p.Zone) || string.Equals(t.Zone, p.Zone, StringComparison.OrdinalIgnoreCase)) &&
       p.UseFrom < t.EndsAt && t.StartsAt < p.UseUntil;

  private static PublicOffer Project(LiveOffer row, VenueStock stock)
  {
    var p = Terms(row.TermsJson);
    var tables = stock.Tables.Where(t => Matches(t, p) && !stock.Occupied.Contains(t.Id))
      .Select(t => new OfferTable(t.Id, t.TableCode, t.Zone, t.Capacity, t.Price,
        OfferPricing.UnitPrice(t.Price, p.Kind.ToString(), p.Value), t.StartsAt, t.EndsAt)).ToArray();
    var ticket = stock.Tickets.Find(t => t.Id.Value == p.TicketTypeId);
    int available = p.TicketTypeId is null ? tables.Length :
      ticket == null ? 0 : ticket.Remaining + stock.ExpiredTickets.GetValueOrDefault(ticket.Id.Value);
    int? left = row.Quota.HasValue ? Math.Max(0, row.Quota.Value - stock.Claimed.GetValueOrDefault(row.Id)) : null;
    return new(row.Id, row.VenueId, p.Name, p.Description, p.Kind, p.Value, p.Terms, p.Sponsor,
      row.EndsAt, p.UseFrom, p.UseUntil, left, available, row.IsFlash, tables, p.TicketTypeId,
      ticket?.Price, ticket == null ? null : OfferPricing.UnitPrice(ticket.Price, p.Kind.ToString(), p.Value));
  }

  private static DealItem Deal(LiveOffer row, PublicOffer offer, DateTimeOffset now)
  {
    DealState state;
    if (row.Ended || row.EndsAt <= now || offer.UseUntil <= now)
    {
      state = DealState.Ended;
    }
    else if (row.Paused)
    {
      state = DealState.Paused;
    }
    else if (offer.Remaining == 0 || offer.Available == 0)
    {
      state = DealState.SoldOut;
    }
    else
    {
      state = DealState.Active;
    }

    return new(row.Id, row.PromotionId, offer.Name, state, offer.Remaining, offer.Available, row.EndsAt, row.Version, row.IsFlash);
  }

  public async Task<IReadOnlyList<PublicOffer>> ForVenuesAsync(IReadOnlyCollection<Guid> venueIds, CancellationToken ct)
  {
    var now = Now;
    var venues = venueIds.Distinct().Select(x => new VenueId(x)).ToArray();
    var active = await venueRepository.Query().AsNoTracking().Where(x => x.IsActive && venues.Contains(x.Id)).Select(x => x.Id).ToArrayAsync(ct);
    var ids = active.Select(x => x.Value).ToArray();
    var rows = await liveOfferRepository.Query().AsNoTracking().Where(x => ids.Contains(x.VenueId) && !x.Ended && !x.Paused && x.EndsAt > now)
      .OrderBy(x => x.EndsAt).ToListAsync(ct);
    var result = new List<PublicOffer>();

    if (rows.Count == 0)
    {
      return result;
    }

    var stocks = await StockForVenues(rows.Select(x => x.VenueId).Distinct().ToArray(), now, ct);
    foreach (var row in rows)
    {
      if (Terms(row.TermsJson).Basis != null)
      {
        continue;
      }
      var offer = Project(row, stocks[row.VenueId]);
      if (Deal(row, offer, now).State == DealState.Active)
      {
        result.Add(offer);
      }
    }
    return result;
  }

  public async Task<DealItem[]> Deals(Guid venue, CancellationToken ct)
  {
    await RequireAny(venue, ct, ClubPermissionGroups.DealReader);
    var now = Now;
    var stock = await Stock(venue, now, ct);
    var rows = await liveOfferRepository.Query().AsNoTracking().Where(x => x.VenueId == venue).OrderByDescending(x => x.EndsAt).ToListAsync(ct);
    return rows.Select(x => Deal(x, Project(x, stock), now)).ToArray();
  }

  private async Task CheckActivation(LiveOffer offer, VenueStock stock, int? quota, CancellationToken ct)
  {
    var p = Terms(offer.TermsJson);
    Check(await venueRepository.Query().AnyAsync(v => v.Id == new VenueId(offer.VenueId) && v.IsActive, ct), "venueId", "This venue is not accepting bookings.");
    Check((p.Basis.HasValue || p.ClaimFrom <= Now) && p.ClaimUntil > Now && offer.EndsAt > p.ClaimFrom, "claimFrom", "The promotion is outside its claim period.");
    Check(offer.EndsAt > Now && offer.EndsAt <= p.ClaimUntil && offer.EndsAt <= p.UseUntil, "endsAt", "Choose a future end time within both the claim and redemption periods.");
    Check(offer.Quota is null or > 0, "quota", "The quota must be greater than zero.");
    Check(p.Quota == null || offer.Quota is not null && offer.Quota <= p.Quota, "quota", "The quota exceeds the promotion template limit.");
    await ValidateSponsor(offer.VenueId, p, offer.EndsAt, ct);
    if (p.TicketTypeId is Guid ticketId)
    {
      var locked = await LockTickets(ticketId, ct);
      int index = stock.Tickets.FindIndex(t => t.Id == locked.Id);
      if (index >= 0)
      {
        stock.Tickets[index] = locked;
      }
    }
    var publicOffer = Project(offer, stock);
    var available = p.Basis.HasValue ? await CountDealSessions(offer, p, stock, ct) : publicOffer.Available;
    Check(available > 0, "inventory", "No eligible tables or tickets are on sale for this promotion.", 409);
    Check(quota == null || quota <= available, "quota", "The quota exceeds the number of eligible tables or tickets available.", 409);

    var otherOffers = await liveOfferRepository.Query().AsNoTracking().Where(x => x.VenueId == offer.VenueId && x.Id != offer.Id &&
      !x.Paused && !x.Ended && x.EndsAt > Now).ToListAsync(ct);
    foreach (var other in otherOffers)
    {
      var otherTerms = Terms(other.TermsJson);

      if (other.PromotionId == offer.PromotionId)
      {
        throw new CommerceException("This promotion already has an active offer.", 409, "promotionId");
      }

      if (p.Stackable && otherTerms.Stackable)
      {
        continue;
      }

      if (p.UseFrom >= otherTerms.UseUntil || otherTerms.UseFrom >= p.UseUntil)
      {
        continue;
      }

      bool overlaps = p.TicketTypeId != null && p.TicketTypeId == otherTerms.TicketTypeId ||
        stock.Tables.Any(t => Matches(t, p) && Matches(t, otherTerms));
      Check(!overlaps, "promotionId", "An incompatible promotion is already active for this table or ticket.", 409);
    }
  }

  private async Task<int> CountDealSessions(LiveOffer offer, PromotionInput terms, VenueStock stock, CancellationToken ct)
  {
    var site = Found(await venueRepository.FindAsync(v => v.Id == new VenueId(offer.VenueId), ct));
    var rules = await Rules(offer.VenueId, ct);
    var now = Now;
    var today = PerformanceTime.ServiceDate(now, site.TimeZoneId);
    var end = today.AddDays(rules.HorizonDays);
    var overrides = await Catalog<BookingDateOverride>().Query().AsNoTracking().Where(x => x.VenueId == offer.VenueId &&
      x.ServiceDate >= today && x.ServiceDate < end).ToDictionaryAsync(x => x.ServiceDate, x => ReadJson<BookingException>(x.DetailsJson), ct);
    var count = 0;
    foreach (var table in stock.Tables.Where(t => t.ServiceDate >= today && t.ServiceDate < end && Matches(t, terms) && !stock.Occupied.Contains(t.Id)))
    {
      var date = table.ServiceDate!.Value;
      var hours = EffectiveHours(rules, overrides.GetValueOrDefault(date), date);
      if (hours == null)
      {
        continue;
      }
      var range = HoursRange(date, hours, site.TimeZoneId);
      var saleStart = new[] { now, terms.ClaimFrom, table.SaleFrom ?? now }.Max();
      var saleEnd = new[] { offer.EndsAt, terms.ClaimUntil, table.SaleUntil ?? offer.EndsAt, range.End.AddMinutes(-rules.CutoffMinutesBeforeClose) }.Min();
      if (saleStart < saleEnd && DealArrivals(EligibleArrivals(table, rules, date, site.TimeZoneId, range.Start, range.End, saleStart),
        terms, date, site.TimeZoneId).Length > 0)
      {
        count++;
      }
    }
    return count;
  }

  private sealed record SavedOfferResponse(string Request, DealItem Result);

  private async Task<DealItem?> Replay(Guid venue, Guid key, string payload, CancellationToken ct)
  {
    Check(key != Guid.Empty, "requestKey", "A request key is required.");
    var found = await commerceReceiptRepository.Query().AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == current.UserId && x.RequestKey == key, ct);

    if (found == null)
    {
      return null;
    }

    var saved = JsonSerializer.Deserialize<SavedOfferResponse>(found.Payload);
    Check(found.VenueId == venue && payload == (saved?.Request ?? found.Payload), "requestKey", "This request key was already used with different data.", 409);

    if (saved?.Result != null)
    {
      return saved.Result;
    }
    // Receipts written before response snapshots were added still recover their original offer.
    var row = await FindOffer(venue, found.OfferId, ct);
    return Deal(row, Project(row, await Stock(venue, Now, ct)), Now);
  }

  private void Remember(Guid venue, Guid key, string payload, DealItem result)
    => commerceReceiptRepository.Add(new CommerceReceipt
    {
      VenueId = venue,
      ActorId = current.UserId,
      RequestKey = key,
      Payload = Json(new SavedOfferResponse(payload, result)),
      OfferId = result.Id
    });

  private async Task<LiveOffer> FindOffer(Guid venue, Guid id, CancellationToken ct)
    => Found(await liveOfferRepository.Query().SingleOrDefaultAsync(x => x.Id == id && x.VenueId == venue, ct));

  public Task<DealItem> Activate(Guid venue, ActivateOffer input, bool preview, CancellationToken ct)
    => Write(venue, async () =>
    {
      if (preview)
      {
        await RequireAny(venue, ct, ClubPermissionGroups.PromotionReader);
      }
      else
      {
        await Require(venue, ct, input.IsFlash ? ClubPermission.FlashDealsActivate : ClubPermission.PromotionsManage);
      }

      var payload = Json(input);

      if (!preview && await Replay(venue, input.RequestKey, payload, ct) is { } previous)
      {
        return previous;
      }

      var stock = await Stock(venue, Now, ct);
      var template = Found(await promotionTemplateRepository.Query().SingleOrDefaultAsync(x => x.VenueId == venue && x.Id == input.PromotionId, ct));
      MatchVersion(template.Version, input.Version);
      var row = new LiveOffer
      {
        VenueId = venue,
        PromotionId = template.Id,
        TermsJson = template.TermsJson,
        IsFlash = input.IsFlash,
        EndsAt = input.EndsAt.ToUniversalTime(),
        Quota = input.Quota
      };
      await CheckActivation(row, stock, input.Quota, ct);
      var summary = Deal(row, Project(row, stock), Now);

      if (preview)
      {
        return summary with { State = DealState.Ready };
      }

      liveOfferRepository.Add(row);
      Remember(venue, input.RequestKey, payload, summary);
      Audit(venue, "offer.activated", row.Id, null, summary);
      return summary;
    }, ct);

  public Task<DealItem> Change(Guid venue, Guid id, string action, ChangeDeal input, CancellationToken ct)
    => Write(venue, async () =>
    {
      await RequireAny(venue, ct, action == "resume" ? ClubPermissionGroups.DealResumeOperator : ClubPermissionGroups.DealStopOperator);
      var row = await FindOffer(venue, id, ct);
      await Require(venue, ct, !row.IsFlash ? ClubPermission.PromotionsManage :
        action == "resume" ? ClubPermission.FlashDealsActivate : ClubPermission.FlashDealsStop);
      var payload = Json(new { id, action, input });

      if (await Replay(venue, input.RequestKey, payload, ct) is { } previous)
      {
        return previous;
      }

      var stock = await Stock(venue, Now, ct);
      var before = Deal(row, Project(row, stock), Now);
      MatchVersion(row.Version, input.Version);
      Check(before.State != DealState.Ended, "state", "This offer has ended.", 409);
      switch (action)
      {
        case "pause":
          Check(!row.Paused, "state", "This offer is already paused.", 409);
          row.Paused = true;
          break;
        case "resume":
          Check(row.Paused, "state", "Only a paused offer can be resumed.", 409);
          await CheckActivation(row, stock, null, ct);
          Check(before.Remaining != 0, "quota", "No claims remain.", 409);
          row.Paused = false;
          break;
        case "end":
          row.Ended = true;
          break;
        default: throw new CommerceException("Unknown action.", 404);
      }
      row.Version++;
      var result = Deal(row, Project(row, stock), Now);
      Remember(venue, input.RequestKey, payload, result);
      Audit(venue, $"offer.{action}", id, before, result);
      return result;
    }, ct);
}
