namespace Cozy.Infrastructure.Features.Promotions;

using System.Security.Cryptography;
using System.Text;
using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Promotions;

public sealed partial class CommerceService
{
  private readonly IRepository<BookingLine> bookingLineRepository = unitOfWork.Repository<BookingLine>();
  private readonly IRepository<BookingPaymentAttempt> paymentAttemptRepository = unitOfWork.Repository<BookingPaymentAttempt>();
  private IQueryable<BookingLine> BookingLines(Guid id) => bookingLineRepository.Query().Where(l => l.ReservationId == id);

  private static bool HasNightSelection(HoldInput i) => i.ProductKind != null || i.ServiceDate != null ||
    i.SessionId != null || i.GigId != null || i.TicketLines != null || i.PartySize != null || i.ArrivalAt != null || i.SelectionVersion != null;

  private static CommerceException Conflict(BookingErrorCode code, string field, string message)
    => new(message, 409, field, (int)code);

  private static void Available(bool available, string field)
  {
    if (!available)
      throw Conflict(BookingErrorCode.StockUnavailable, field, "This selection is no longer available.");
  }

  private static void VersionAgreed(string? supplied, string? actual)
  {
    if (actual == null || supplied != actual)
      throw Conflict(BookingErrorCode.SelectionChanged, "selectionVersion", "The price or terms have changed. Review the current selection.");
  }

  private static BookingTicketLineInput[] ValidateSelection(HoldInput i)
  {
    Check(i.ProductKind.HasValue && Enum.IsDefined(i.ProductKind.Value) && i.ServiceDate.HasValue, "productKind", "Select a product and service date.");
    Check(i.InventoryId == null && i.TicketTypeId == null && i.Quantity == 1, "productKind", "Choose one booking format.");
    if (i.ProductKind == BookingProductKind.Tickets)
    {
      Check(i.SessionId == null && i.PartySize == null && i.ArrivalAt == null && i.DealId == null && i.SelectionVersion == null &&
        i.GigId.HasValue && i.GigId != Guid.Empty, "gigId", "Select ticket tiers from one event.");
      Check(i.TicketLines is { Count: > 0 and <= 100 } && i.TicketLines.All(l => l != null && l.TicketTypeId != Guid.Empty &&
        l.Quantity is > 0 and <= 100 && !string.IsNullOrWhiteSpace(l.SelectionVersion) && l.SelectionVersion.Length <= 256),
        "ticketLines", "Supply positive tier quantities and their selection versions.");
      var sorted = i.TicketLines!.OrderBy(l => l.TicketTypeId).ToArray();
      Check(sorted.DistinctBy(l => l.TicketTypeId).Count() == sorted.Length, "ticketLines", "Each tier may appear only once.");
      return sorted;
    }
    Check(i.TicketLines == null && i.GigId == null && i.SessionId.HasValue && i.SessionId != Guid.Empty &&
      i.PartySize is > 0 && i.ArrivalAt.HasValue && !string.IsNullOrWhiteSpace(i.SelectionVersion) && i.SelectionVersion.Length <= 256 &&
      i.DealId != Guid.Empty && (i.DealId.HasValue == (i.ProductKind == BookingProductKind.Deal)),
      "sessionId", "Choose one table, party size, available arrival and current terms for this product.");
    return [];
  }

  private Task<BookingItem> HoldNight(HoldInput i, CancellationToken ct)
  {
    var lines = ValidateSelection(i);
    var canonical = Json(i with { ArrivalAt = i.ArrivalAt?.ToUniversalTime(), TicketLines = lines });
    var intentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    return Write(i.VenueId, async () =>
    {
      var previous = await promotionReservationRepository.Query().SingleOrDefaultAsync(r => r.UserId == current.UserId && r.RequestKey == i.RequestKey, ct);
      if (previous != null)
      {
        if (previous.IntentHash != intentHash)
          throw Conflict(BookingErrorCode.RequestKeyConflict, "requestKey", "This request key has already been used for a different selection.");
        return await Booking(previous, ct);
      }
      if (await ticketOrderRepository.Query().AnyAsync(o => o.BuyerUserId == current.UserId && o.RequestKey == i.RequestKey, ct))
        throw Conflict(BookingErrorCode.RequestKeyConflict, "requestKey", "This request key has already been used for a ticket order.");

      var venue = Found(await venueRepository.Query().AsNoTracking().SingleOrDefaultAsync(v => v.Id == new VenueId(i.VenueId) && v.IsActive, ct));
      var options = await BookingOptions(i.VenueId, i.ServiceDate!.Value, i.PartySize, ct);
      Available(options.State == BookingDayState.Open, "serviceDate");
      var now = Now;
      var row = new PromotionReservation
      {
        VenueId = i.VenueId,
        UserId = current.UserId,
        RequestKey = i.RequestKey,
        IntentHash = intentHash,
        InventoryId = i.SessionId,
        DealId = i.DealId,
        ServiceDate = i.ServiceDate,
        ProductKind = i.ProductKind.ToString(),
        VenueName = venue.Name,
        TimeZoneId = options.TimeZoneId,
        PolicyVersion = options.PolicyVersion,
        Terms = options.PolicyText,
        PartySize = i.PartySize,
        ArrivalAt = i.ArrivalAt?.ToUniversalTime(),
        Sponsor = "Venue",
        CreatedAt = now,
        ExpiresAt = now.AddMinutes(options.HoldMinutes)
      };
      row.Reference = row.Id.ToString("N").ToUpperInvariant();
      var amounts = i.ProductKind == BookingProductKind.Tickets
        ? await ReserveNightTickets(row, i.GigId!.Value, lines, options, ct)
        : await ReserveNightTable(row, i.SelectionVersion!, options, ct);
      row.Price = amounts.PayNow;
      row.MoneyJson = Json(amounts);
      var last = row.ArrivalAt ?? row.UseUntil;
      if (last < row.ExpiresAt) row.ExpiresAt = last;
      Available(row.ExpiresAt > Now, "serviceDate");
      promotionReservationRepository.Add(row);
      // A first response includes the same persisted line snapshots as a replay.
      await unitOfWork.SaveChangesAsync(ct);
      return await Booking(row, ct);
    }, ct);
  }

  private async Task<BookingMoney> ReserveNightTickets(PromotionReservation row, Guid gigId, BookingTicketLineInput[] lines,
    BookingOptions options, CancellationToken ct)
  {
    var performance = options.Events.SingleOrDefault(e => e.GigId == gigId)
      ?? throw Conflict(BookingErrorCode.StockUnavailable, "gigId", "This event has no bookable tickets for the selected night.");
    row.GigId = gigId;
    row.Name = performance.Title;
    row.FirstPerformanceAt = row.UseFrom = performance.StartsAt.ToUniversalTime();
    row.UseUntil = performance.EndsAt.ToUniversalTime();
    foreach (var selected in lines)
    {
      var tier = performance.Tiers.SingleOrDefault(t => t.TicketTypeId == selected.TicketTypeId)
        ?? throw Conflict(BookingErrorCode.StockUnavailable, "ticketLines", "A ticket tier is unavailable for this event.");
      VersionAgreed(selected.SelectionVersion, tier.SelectionVersion);
      Check(selected.Quantity <= tier.MaxPerBooking, "ticketLines", "The selected quantity exceeds the tier limit.");
      var stock = await LockTickets(tier.TicketTypeId, ct);
      Available(tier.Eligible && stock.GigId == gigId && stock.Remaining >= selected.Quantity, "ticketLines");
      stock.Reserve(selected.Quantity);
      bookingLineRepository.Add(new BookingLine
      {
        ReservationId = row.Id,
        SourceId = tier.TicketTypeId,
        Name = tier.Name,
        Quantity = selected.Quantity,
        UnitPrice = tier.UnitPrice
      });
      row.Quantity += selected.Quantity;
      row.OriginalPrice += selected.Quantity * tier.UnitPrice;
    }
    return new("THB", BookingPriceBasis.Admission, row.OriginalPrice, 0, 0, row.OriginalPrice, 0);
  }

  private async Task<BookingMoney> ReserveNightTable(PromotionReservation row, string version, BookingOptions options, CancellationToken ct)
  {
    var table = options.Tables.SingleOrDefault(t => t.SessionId == row.InventoryId)
      ?? throw Conflict(BookingErrorCode.StockUnavailable, "sessionId", "This table is unavailable on the selected night.");
    var session = Found(await tableSessionRepository.Query().SingleOrDefaultAsync(s => s.Id == row.InventoryId && s.VenueId == row.VenueId, ct));
    Check(row.PartySize <= options.PartyLimit && row.PartySize <= table.Capacity, "partySize", "The party exceeds the allowed capacity.");
    Available(!await Occupied(row.VenueId, Now).AnyAsync(r => r.InventoryId == row.InventoryId, ct), "sessionId");
    row.TableCode = table.Code;
    row.Name = $"Table {table.Code}";
    row.GigId = session.GigId;
    if (session.GigId is Guid gig)
      row.FirstPerformanceAt = await gigRepository.Query().Where(g => g.Id == new GigId(gig)).Select(g => (DateTimeOffset?)g.StartsAtUtc).SingleOrDefaultAsync(ct);
    row.UseFrom = session.StartsAt;
    row.UseUntil = session.EndsAt;
    var money = table.Money;
    var arrivals = table.ArrivalInstants;
    var currentVersion = table.SelectionVersion;
    string[] inclusions = [];
    if (row.DealId is Guid dealId)
    {
      var deal = options.Deals.SingleOrDefault(d => d.DealId == dealId);
      var eligible = deal?.Sessions.SingleOrDefault(s => s.SessionId == row.InventoryId);
      Available(eligible != null && deal!.Remaining != 0, "dealId");
      var terms = Terms((await FindOffer(row.VenueId, dealId, ct)).TermsJson);
      var claimed = await Occupied(row.VenueId, Now).CountAsync(r => r.DealId == dealId && r.UserId == row.UserId, ct);
      Available(claimed < terms.PerAccount, "dealId");
      row.Name = deal!.Name;
      row.Terms = string.Join("\n", new[] { row.Terms, terms.Description, deal.Terms }.Where(s => !string.IsNullOrWhiteSpace(s)));
      row.Sponsor = terms.Sponsor;
      if (deal.UseFrom > row.UseFrom) row.UseFrom = deal.UseFrom.ToUniversalTime();
      if (deal.UseUntil < row.UseUntil) row.UseUntil = deal.UseUntil.ToUniversalTime();
      inclusions = deal.Inclusions;
      money = eligible!.Money;
      arrivals = eligible.ArrivalInstants;
      currentVersion = eligible.SelectionVersion;
    }
    else Available(table.Eligible && money != null, "sessionId");
    VersionAgreed(version, currentVersion);
    Check(row.ArrivalAt > Now && arrivals.Contains(row.ArrivalAt!.Value), "arrivalAt", "Select an available future arrival time.");
    row.Quantity = 1;
    row.OriginalPrice = table.Money?.BasisAmount ?? session.Price;
    bookingLineRepository.Add(new BookingLine
    {
      ReservationId = row.Id,
      SourceId = session.Id,
      Name = row.Name,
      Quantity = 1,
      UnitPrice = money!.BasisAmount,
      Inclusions = inclusions
    });
    return money;
  }
}
