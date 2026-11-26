namespace Cozy.Infrastructure.Features.Promotions;

using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Promotions;
using System.Text.Json;

public sealed partial class CommerceService
{
  private async Task<TicketType> LockTickets(Guid ticketId, CancellationToken ct)
    => Found(await commerceRepository.LockTicketStockAsync(ticketId, ct));

  private async Task Release(PromotionReservation row, ReservationStatus reason, CancellationToken ct)
  {
    if (row.Status != ReservationStatus.Held)
    {
      return;
    }

    if (row.ProductKind == nameof(BookingProductKind.Tickets))
    {
      foreach (var line in await BookingLines(row.Id).OrderBy(l => l.SourceId).ToListAsync(ct))
      {
        (await LockTickets(line.SourceId, ct)).Release(line.Quantity);
      }
    }
    else if (row.TicketTypeId is Guid id)
    {
      (await LockTickets(id, ct)).Release(row.Quantity);
    }

    row.Status = reason;
    row.StatusReason = reason.ToString();
  }

  private async Task ExpireLocked(Guid venue, CancellationToken ct)
  {
    var now = Now;
    var expired = await promotionReservationRepository.Query().Where(x => x.VenueId == venue && x.Status == ReservationStatus.Held &&
      x.ExpiresAt <= now).OrderBy(x => x.TicketTypeId).ToListAsync(ct);
    foreach (var row in expired)
    {
      await Release(row, ReservationStatus.Expired, ct);
    }

    if (expired.Count > 0)
    {
      await unitOfWork.SaveChangesAsync(ct);
    }
  }

  public async Task ExpirePending(CancellationToken ct)
  {
    var now = Now;
    var venues = await promotionReservationRepository.Query().Where(x => x.Status == ReservationStatus.Held && x.ExpiresAt <= now)
      .Select(x => x.VenueId).Distinct().Take(200).ToListAsync(ct);
    foreach (var venue in venues)
    {
      await Write(venue, () => Task.FromResult(true), ct);
    }
  }

  public Task<BookingItem> Hold(HoldInput input, CancellationToken ct)
  {
    RequireCustomer();
    Check(input.RequestKey != Guid.Empty && input.VenueId != Guid.Empty, "requestKey", "A venue ID and a booking request key are required.");
    if (HasNightSelection(input))
    {
      return HoldNight(input, ct);
    }
    Check(input.Quantity is > 0 and <= 100, "quantity", "Select a quantity between 1 and 100.");
    Check(input.TicketTypeId == null || (input.DealId == null && input.InventoryId == null),
      "ticketTypeId", "Select a ticket type, a table, or an offer.");
    return Write(input.VenueId, async () =>
    {
      var venue = input.VenueId;
      var now = Now;
      var prior = await promotionReservationRepository.Query().SingleOrDefaultAsync(x => x.UserId == current.UserId && x.RequestKey == input.RequestKey, ct);

      if (prior != null)
      {
        Check(prior.ProductKind == null && prior.VenueId == venue && prior.InventoryId == input.InventoryId && prior.DealId == input.DealId &&
          (input.DealId != null || prior.TicketTypeId == input.TicketTypeId) && prior.Quantity == input.Quantity,
          "requestKey", "This request key was already used for another booking.", 409);
        return await Booking(prior, ct);
      }

      Check(!await ticketOrderRepository.Query().AnyAsync(o => o.BuyerUserId == current.UserId && o.RequestKey == input.RequestKey, ct),
        "requestKey", "This request key was already used for a ticket order.", 409);
      Check(await venueRepository.Query().AnyAsync(x => x.Id == new VenueId(venue) && x.IsActive, ct), "venueId", "This venue is not accepting bookings.", 409);
      var stock = await Stock(venue, now, ct);
      var reservation = new PromotionReservation
      {
        VenueId = venue,
        UserId = current.UserId,
        RequestKey = input.RequestKey,
        DealId = input.DealId,
        InventoryId = input.InventoryId,
        Quantity = input.Quantity,
        CreatedAt = now,
        ExpiresAt = now.AddMinutes(10),
        Sponsor = "Venue"
      };
      PromotionInput? terms = null;
      if (input.DealId is Guid deal)
      {
        var offer = await FindOffer(venue, deal, ct);
        var projection = Project(offer, stock);
        terms = Terms(offer.TermsJson);
        Check(terms.Basis == null, "dealId", "Select this offer from the dated booking options.", 409);
        Check(Deal(offer, projection, now).State == DealState.Active && terms.ClaimFrom <= now, "dealId", "This offer is no longer accepting bookings.", 409);
        Check(projection.Remaining == null || projection.Remaining >= input.Quantity, "quantity", "The offer does not have enough claims remaining.", 409);
        var claimed = await Occupied(venue, now).Where(x => x.DealId == deal && x.UserId == current.UserId).SumAsync(x => x.Quantity, ct);
        Check(input.Quantity <= terms.PerAccount - claimed, "quantity", "The quantity exceeds the remaining allowance for this account.", 409);
        reservation.Name = terms.Name;
        reservation.Terms = string.Join("\n", new[] { terms.Description, terms.Terms }.Where(s => !string.IsNullOrWhiteSpace(s)));
        reservation.Sponsor = terms.Sponsor;
        reservation.UseFrom = terms.UseFrom.ToUniversalTime();
        reservation.UseUntil = terms.UseUntil.ToUniversalTime();
      }

      decimal unitPrice;
      if ((terms?.TicketTypeId ?? input.TicketTypeId) is Guid ticketId)
      {
        Check(input.InventoryId == null, "inventoryId", "Select a ticket for this offer.");
        Check(stock.Tickets.Any(t => t.Id.Value == ticketId), "ticketTypeId", "This ticket type is unavailable at this venue.", 409);
        var type = await LockTickets(ticketId, ct);
        if (type.BookingVersion > 0)
        {
          var eventDate = await gigRepository.Query().Where(g => g.Id == new GigId(type.GigId)).Select(g => g.Date).SingleAsync(ct);
          var options = await BookingOptions(venue, eventDate, null, ct);
          var tier = options.Events.SelectMany(e => e.Tiers).SingleOrDefault(t => t.TicketTypeId == ticketId);
          Check(options.State == BookingDayState.Open && tier?.Eligible == true, "ticketTypeId", "Ticket sales are closed.", 409);
          Check(input.Quantity <= tier!.MaxPerBooking, "quantity", "The selected quantity exceeds the booking limit.", 409);
        }
        Check(type.Remaining >= input.Quantity, "quantity", "There are not enough tickets for the selected quantity.", 409);
        var gig = await gigRepository.Query().AsNoTracking().SingleAsync(g => g.Id == new GigId(type.GigId), ct);
        type.Reserve(input.Quantity);
        reservation.TicketTypeId = ticketId;
        reservation.GigId = type.GigId;
        if (terms == null)
        {
          reservation.Name = type.Name;
          reservation.UseFrom = gig.StartsAtUtc;
          reservation.UseUntil = gig.EndsAtUtc;
        }
        if (gig.EndsAtUtc < reservation.ExpiresAt)
        {
          reservation.ExpiresAt = gig.EndsAtUtc;
        }
        unitPrice = type.Price;
      }
      else
      {
        Check(input.Quantity == 1 && input.InventoryId.HasValue, "inventoryId", "Select one table per booking.");
        var table = stock.Tables.Find(x => x.Id == input.InventoryId);

        if (table == null || table.ServiceDate != null || stock.Occupied.Contains(table.Id) || terms != null && !Matches(table, terms))
        {
          throw new CommerceException("The selected table is unavailable or ineligible for this booking.", 409, "inventoryId");
        }

        reservation.TableCode = table.TableCode;
        reservation.GigId = table.GigId;
        if (terms == null)
        {
          reservation.Name = $"Table {table.TableCode}";
        }
        reservation.UseFrom = terms == null || table.StartsAt > reservation.UseFrom ? table.StartsAt : reservation.UseFrom;
        reservation.UseUntil = terms == null || table.EndsAt < reservation.UseUntil ? table.EndsAt : reservation.UseUntil;
        unitPrice = table.Price;
      }
      if (reservation.UseUntil < reservation.ExpiresAt)
      {
        reservation.ExpiresAt = reservation.UseUntil;
      }

      Check(reservation.ExpiresAt > Now, "expiresAt", "The booking period has ended.", 409);
      reservation.OriginalPrice = unitPrice * input.Quantity;
      reservation.Price = (terms == null ? unitPrice : OfferPricing.UnitPrice(unitPrice, terms.Kind.ToString(), terms.Value)) * input.Quantity;
      promotionReservationRepository.Add(reservation);
      return await Booking(reservation, ct);
    }, ct);
  }

  private async Task<BookingItem> Booking(PromotionReservation x, CancellationToken ct)
  {
    var benefit = await bookingBenefitRepository.FindByKeyAsync([x.Id], ct);
    var used = await redemptionRepository.FindByKeyAsync([x.Id], ct);
    var lines = await BookingLines(x.Id).AsNoTracking().OrderBy(l => l.SourceId).ToArrayAsync(ct);
    var codes = await AdmissionCodes([x], lines, ct);
    var venueName = x.VenueName ?? await venueRepository.Query().Where(v => v.Id == new VenueId(x.VenueId)).Select(v => v.Name).SingleOrDefaultAsync(ct);
    return Booking(x, benefit, used, codes.GetValueOrDefault(x.Id), lines, venueName);
  }

  private async Task<Dictionary<Guid, string[]>> AdmissionCodes(IEnumerable<PromotionReservation> rows, BookingLine[] lines, CancellationToken ct)
  {
    var orders = rows.Where(x => x.Status == ReservationStatus.Confirmed && x.TicketTypeId.HasValue)
      .ToDictionary(x => x.Id, x => (Booking: x.Id, Type: x.TicketTypeId!.Value));
    foreach (var line in lines.Where(l => l.OrderId.HasValue))
    {
      orders.Add(line.OrderId!.Value, (line.ReservationId, line.SourceId));
    }

    if (orders.Count == 0)
    {
      return [];
    }

    var ids = orders.Keys.ToArray();
    var tickets = await ticketRepository.Query().AsNoTracking().Where(t => ids.Contains(t.TicketOrderId) &&
      t.OwnerUserId == current.UserId && t.Status == TicketStatus.Issued)
      .OrderBy(t => t.Code).Select(t => new { t.TicketOrderId, t.TicketTypeId, t.Code }).ToArrayAsync(ct);
    return tickets.Where(t => orders[t.TicketOrderId].Type == t.TicketTypeId).GroupBy(t => orders[t.TicketOrderId].Booking)
      .ToDictionary(g => g.Key, g => g.Select(t => t.Code).ToArray());
  }

  private BookingItem Booking(PromotionReservation x, BookingBenefit? benefit, Redemption? used, string[]? codes, IEnumerable<BookingLine> lines, string? venueName)
  {
    var status = x.Status == ReservationStatus.Held && x.ExpiresAt <= Now ? ReservationStatus.Expired : x.Status;
    var money = x.MoneyJson == null ? new BookingMoney("THB", BookingPriceBasis.LegacyFullPrice, x.Price, 0, 0, x.Price, 0)
      : JsonSerializer.Deserialize<BookingMoney>(x.MoneyJson);
    var paid = x.ProductKind == null && status == ReservationStatus.Confirmed ? x.Price : x.PaidAmount;
    var paymentState = status switch
    {
      ReservationStatus.Reconciliation => "Review",
      ReservationStatus.Confirmed => "Paid",
      ReservationStatus.Failed => "Failed",
      ReservationStatus.Held when x.CheckoutStartedAt.HasValue || x.CheckoutUrl != null => "Processing",
      _ => "Unpaid"
    };
    bool tickets = x.ProductKind == nameof(BookingProductKind.Tickets) || x.TicketTypeId != null;
    var entitlement = status != ReservationStatus.Confirmed ? "Unavailable" :
      tickets ? (codes is { Length: > 0 } ? "Available" : "NoUsableTickets") : used == null ? "Available" : "Redeemed";
    return new(x.Id, x.VenueId, x.DealId, x.Name, x.TableCode, (BookingState)status, x.OriginalPrice, x.Price,
      x.ExpiresAt, benefit?.UseFrom ?? x.UseFrom, benefit?.UseUntil ?? x.UseUntil, benefit?.Terms ?? x.Terms,
      benefit?.Sponsor ?? x.Sponsor, benefit?.Code, used?.UsedAt, x.Id.ToString("N"), status == ReservationStatus.Held ? x.CheckoutUrl : null,
      codes, x.Reference ?? x.Id.ToString("N").ToUpperInvariant(), x.ServiceDate, x.TimeZoneId, venueName, x.BookingName,
      x.PartySize, x.ArrivalAt, x.GigId, x.FirstPerformanceAt, Enum.TryParse<BookingProductKind>(x.ProductKind, out var kind) ? kind : null,
      lines.Select(l => new BookingLineItem(l.SourceId, l.Name, l.Quantity, l.UnitPrice, l.Inclusions)).ToArray(),
      money, paid, x.PolicyVersion ?? (x.ProductKind == null ? 0 : null), x.AcceptedAt, paymentState, x.StatusReason,
      x.ProductKind == null || tickets ? null : used == null ? "Expected" : "Arrived", Now, entitlement, x.CreatedAt, status == ReservationStatus.Held ? x.PaymentQrData : null, x.PaymentMethod, x.PaymentEmail);
  }

  private async Task<PromotionReservation> Owned(Guid id, CancellationToken ct)
  {
    RequireCustomer();
    return Found(await promotionReservationRepository.Query().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.UserId == current.UserId, ct));
  }

  public async Task<BookingItem> MyBooking(Guid id, CancellationToken ct) => await Booking(await Owned(id, ct), ct);

  public async Task<BookingItem[]> MyBookings(CancellationToken ct, int? limit = null, DateTimeOffset? before = null, Guid? beforeId = null)
  {
    RequireCustomer();
    Check(limit is null or > 0 and <= 100, "limit", "Choose a page size between 1 and 100.");
    var page = promotionReservationRepository.Query().AsNoTracking().Where(r => r.UserId == current.UserId);
    if (before.HasValue)
    {
      var cutoff = before.Value.ToUniversalTime();
      page = beforeId is Guid cursorId
        ? page.Where(r => r.CreatedAt < cutoff || r.CreatedAt == cutoff && r.Id.CompareTo(cursorId) < 0)
        : page.Where(r => r.CreatedAt < cutoff);
    }
    page = page.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);
    if (limit.HasValue)
    {
      page = page.Take(limit.Value);
    }

    var rows = await (from row in page
                      join benefit in bookingBenefitRepository.Query() on row.Id equals benefit.Id into benefits
                      from benefit in benefits.DefaultIfEmpty()
                      join used in redemptionRepository.Query() on row.Id equals used.Id into redemptions
                      from used in redemptions.DefaultIfEmpty()
                      orderby row.CreatedAt descending, row.Id descending
                      select new { row, benefit, used }).ToListAsync(ct);
    var ids = rows.Select(x => x.row.Id).ToArray();
    var lines = await bookingLineRepository.Query().AsNoTracking().Where(l => ids.Contains(l.ReservationId)).OrderBy(l => l.SourceId).ToArrayAsync(ct);
    var byBooking = lines.ToLookup(l => l.ReservationId);
    var codes = await AdmissionCodes(rows.Select(x => x.row), lines, ct);
    var legacyVenues = rows.Where(x => x.row.VenueName == null).Select(x => new VenueId(x.row.VenueId)).Distinct().ToArray();
    var names = await venueRepository.Query().Where(v => legacyVenues.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Name, ct);
    return rows.Select(x => Booking(x.row, x.benefit, x.used, codes.GetValueOrDefault(x.row.Id), byBooking[x.row.Id],
      x.row.VenueName ?? names.GetValueOrDefault(new VenueId(x.row.VenueId)))).ToArray();
  }

  public async Task<BookingItem> ReleaseHold(Guid id, CancellationToken ct)
  {
    var row = await Owned(id, ct);
    return await Write(row.VenueId, async () =>
    {
      var fresh = await promotionReservationRepository.Query().SingleAsync(r => r.Id == id && r.UserId == current.UserId, ct);
      if (fresh.Status == ReservationStatus.Confirmed || fresh.Status == ReservationStatus.Held &&
        (fresh.CheckoutStartedAt.HasValue || fresh.CheckoutUrl != null))
      {
        throw Conflict(BookingErrorCode.CheckoutStarted, "checkout", "Checkout has already started.");
      }

      await Release(fresh, ReservationStatus.Released, ct);
      return await Booking(fresh, ct);
    }, ct);
  }

  public Task<BookingItem> Checkout(Guid id, CancellationToken ct) => Checkout(id, null, ct);

  public async Task<BookingItem> Checkout(Guid id, BookingCheckoutInput? input, CancellationToken ct)
  {
    var owned = await Owned(id, ct);
    var row = await Write(owned.VenueId, async () =>
    {
      var fresh = await promotionReservationRepository.Query().SingleAsync(r => r.Id == id && r.UserId == current.UserId, ct);
      if (fresh.Status == ReservationStatus.Held && await BookingWindowClosed(fresh, ct))
      {
        await Release(fresh, ReservationStatus.Expired, ct);
      }

      if ((fresh.ProductKind != null || input != null) && (fresh.Status == ReservationStatus.Held || fresh.AcceptedAt != null))
      {
        var name = input?.BookingName?.Trim();
        if (fresh.AcceptedAt.HasValue && (name != fresh.BookingName || input?.AcceptedTerms != true || input.AcceptedPolicyVersion != (fresh.PolicyVersion ?? 0)))
        {
          throw Conflict(BookingErrorCode.CheckoutStarted, "checkout", "Checkout already started with different booking details.");
        }

        Check(!string.IsNullOrWhiteSpace(name) && name.Length <= 60 && !input!.BookingName.Any(char.IsControl), "bookingName", "Enter a booking name up to 60 characters.");
        Check(input!.AcceptedTerms, "acceptedTerms", "Accept the booking terms to check out.");
        if (input.AcceptedPolicyVersion != (fresh.PolicyVersion ?? 0))
        {
          throw Conflict(BookingErrorCode.SelectionChanged, "acceptedPolicyVersion", "Accept the terms shown on this booking.");
        }

        var method = input.PaymentMethod;
        var email = input.PaymentEmail?.Trim();
        Check(method is "Hosted" or "PromptPay", "paymentMethod", "Choose a supported payment method.");
        if (method == "PromptPay")
        {
          Check(email is { Length: > 0 and <= 254 } && System.Net.Mail.MailAddress.TryCreate(email, out var address) && address.Address == email,
            "paymentEmail", "Enter a valid email address for PromptPay.");
        }
        if (fresh.AcceptedAt.HasValue && ((fresh.PaymentMethod ?? "Hosted") != method || fresh.PaymentEmail != email))
        {
          throw Conflict(BookingErrorCode.CheckoutStarted, "paymentMethod", "Checkout already started with different payment details.");
        }
        fresh.PaymentMethod = method;
        fresh.PaymentEmail = email;
        fresh.BookingName = name;
        fresh.AcceptedAt ??= Now;
      }
      if (fresh.Status == ReservationStatus.Held && !fresh.CheckoutStartedAt.HasValue)
      {
        if (fresh.Price > 0)
        {
          Payments.EnsureCheckoutConfigured();
        }
        fresh.CheckoutStartedAt = Now;
        paymentAttemptRepository.Add(new BookingPaymentAttempt { Id = fresh.Id, StartedAt = Now,
          Currency = "THB", ExpectedAmount = fresh.Price, Recipient = fresh.VenueId.ToString("N") });
      }
      return fresh;
    }, ct);
    if (row.Status != ReservationStatus.Held || row.ExpiresAt <= Now || (row.CheckoutUrl != null || row.PaymentQrData != null))
    {
      return await Booking(row, ct);
    }

    var order = new PaymentOrder(id, row.VenueId.ToString("N"), row.Price, "THB", row.PaymentMethod ?? "Hosted", row.PaymentEmail);
    ProviderCheckout checkout = row.Price == 0
      ? new(null, new($"free-{id:N}", $"free-{id:N}", id, order.Recipient, 0, order.Currency, true))
      : await Payments.StartAsync(order, ct);
    if (checkout.Result != null)
    {
      Check(checkout.Result.Reference == row.Id, "reference", "The payment provider reference does not match the booking.", 409);
      await ApplyPayment(checkout.Result, ct);
    }
    else
    {
      Check(checkout.QrData is { Length: > 0 and <= 4096 } && !string.IsNullOrWhiteSpace(checkout.IntentId) ||
        Uri.TryCreate(checkout.Url, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps,
        "checkoutUrl", "The provider returned an invalid checkout URL.", 502);
      await Write(row.VenueId, async () =>
      {
        var fresh = await promotionReservationRepository.Query().SingleAsync(x => x.Id == id, ct);
        if (fresh.Status == ReservationStatus.Held)
        {
          fresh.CheckoutUrl = checkout.Url;
          fresh.PaymentQrData = checkout.QrData;
          fresh.ProviderIntentId = checkout.IntentId;
        }

        return true;
      }, ct);
    }
    return await MyBooking(id, ct);
  }

  public string PaymentSignatureHeader => Payments.SignatureHeader;

  public async Task Callback(byte[] payload, string? signature, CancellationToken ct)
  {
    if (await Payments.VerifyAsync(payload, signature, ct) is { } payment)
    {
      await ApplyPayment(payment, ct);
    }
  }

  private async Task<bool> BookingWindowClosed(PromotionReservation row, CancellationToken ct)
  {
    var now = Now;
    return row.ExpiresAt <= now ||
      (row.GigId is Guid gig && !await gigRepository.Query().AnyAsync(g => g.Id == new GigId(gig) &&
        g.Status == GigStatus.Published && g.EndsAtUtc > now, ct)) ||
      (row.InventoryId is Guid table && !await tableSessionRepository.Query().AnyAsync(t => t.Id == table && t.EndsAt > now, ct));
  }

  public async Task ApplyPayment(VerifiedPayment payment, CancellationToken ct)
  {
    Check(payment.Reference != Guid.Empty && !string.IsNullOrWhiteSpace(payment.EventId) && payment.EventId.Length <= 256 &&
      !string.IsNullOrWhiteSpace(payment.TransactionId) && payment.TransactionId.Length <= 256, "reference", "Invalid provider reference.", 400);
    Check(!string.IsNullOrWhiteSpace(payment.Recipient) && payment.Recipient.Length <= 256 &&
      !string.IsNullOrWhiteSpace(payment.Currency) && payment.Currency.Length <= 16 &&
      payment.Amount >= 0 && payment.Amount <= 999999999999.99m && decimal.Round(payment.Amount, 2) == payment.Amount,
      "payment", "Invalid provider recipient, currency or amount.", 400);
    var venue = await promotionReservationRepository.Query().Where(x => x.Id == payment.Reference).Select(x => (Guid?)x.VenueId).SingleOrDefaultAsync(ct)
      ?? throw new CommerceException("Unknown booking reference.", 404);
    await Write(venue, async () =>
    {
      await locks.LockPaymentAsync(payment.TransactionId, ct);
      var prior = await providerReceiptRepository.FindByKeyAsync([payment.EventId], ct);

      if (prior != null)
      {
        Check(prior.ReservationId == payment.Reference && prior.TransactionId == payment.TransactionId && prior.Amount == payment.Amount &&
          prior.Currency == payment.Currency && prior.Recipient == payment.Recipient && prior.Paid == payment.Paid,
          "eventId", "Provider event has already been used with different data.", 409);
        return true;
      }

      var row = await promotionReservationRepository.Query().SingleAsync(x => x.Id == payment.Reference, ct);
      var receipt = new ProviderReceipt
      {
        Id = payment.EventId,
        ReservationId = row.Id,
        Paid = payment.Paid,
        TransactionId = payment.TransactionId,
        Currency = payment.Currency,
        Amount = payment.Amount,
        Recipient = payment.Recipient,
        ReceivedAt = Now
      };
      providerReceiptRepository.Add(receipt);
      // Providers can send several distinct event IDs for the same capture. Keep the event
      // receipt but submit one reconciliation item and apply the monetary result only once.
      if (payment.Paid && await providerReceiptRepository.Query().AnyAsync(x => x.ReservationId == row.Id &&
        x.TransactionId == payment.TransactionId && x.Paid && x.Recipient == payment.Recipient &&
        x.Amount == payment.Amount && x.Currency == payment.Currency, ct))
      {
        return true;
      }

      var attempt = await paymentAttemptRepository.FindByKeyAsync([row.Id], ct);
      bool valid = (row.ProductKind == null || attempt != null && row.AcceptedAt != null) &&
        payment.Amount == (attempt?.ExpectedAmount ?? row.Price) && payment.Currency == (attempt?.Currency ?? "THB") &&
        string.Equals(payment.Recipient, attempt?.Recipient ?? row.VenueId.ToString("N"), StringComparison.OrdinalIgnoreCase);
      bool reused = await providerReceiptRepository.Query().AnyAsync(x => x.TransactionId == payment.TransactionId && x.ReservationId != row.Id, ct);

      if (!valid || reused)
      {
        receipt.NeedsReconciliation = payment.Paid;
        return true;
      }

      if (!payment.Paid)
      {
        await Release(row, ReservationStatus.Failed, ct);
        return true;
      }

      if (row.Status == ReservationStatus.Confirmed)
      {
        receipt.NeedsReconciliation = !await providerReceiptRepository.Query().AnyAsync(x => x.ReservationId == row.Id &&
          x.TransactionId == payment.TransactionId && x.Paid && !x.NeedsReconciliation, ct);
        return true;
      }

      if (row.Status != ReservationStatus.Held || await BookingWindowClosed(row, ct))
      {
        await Release(row, ReservationStatus.Expired, ct);
        row.Status = ReservationStatus.Reconciliation;
        row.PaidAmount = payment.Amount;
        row.StatusReason = "PaymentAfterRelease";
        receipt.NeedsReconciliation = true;
        return true;
      }

      row.Status = ReservationStatus.Confirmed;
      row.ConfirmedAt = Now;
      row.PaidAmount = payment.Amount;
      row.StatusReason = null;
      if (row.ProductKind == nameof(BookingProductKind.Tickets))
      {
        foreach (var line in await BookingLines(row.Id).OrderBy(l => l.SourceId).ToListAsync(ct))
        {
          var orderId = new TicketOrderId(line.Id);
          IssueTickets(row.UserId, line.SourceId, line.Quantity, line.UnitPrice, orderId, null);
          line.OrderId = orderId.Value;
        }
      }
      else
      {
        bookingBenefitRepository.Add(new BookingBenefit
        {
          Id = row.Id, Price = row.Price, Sponsor = row.Sponsor, Terms = row.Terms,
          UseFrom = row.UseFrom, UseUntil = row.UseUntil
        });
        if (row.TicketTypeId is Guid typeId)
        {
          IssueTickets(row.UserId, typeId, row.Quantity, row.Price / row.Quantity, new TicketOrderId(row.Id),
            row.DealId == null ? row.RequestKey : null);
        }
      }
      return true;
    }, ct);
  }

  private void IssueTickets(Guid owner, Guid typeId, int quantity, decimal unitPrice, TicketOrderId id, Guid? requestKey)
  {
    var order = TicketOrder.FromPromotion(typeId, owner, quantity, unitPrice, id, requestKey);
    order.MarkPaid();
    order.MarkIssued();
    ticketOrderRepository.Add(order);
    for (int i = 0; i < quantity; i++)
    {
      ticketRepository.Add(Ticket.Issue(id.Value, typeId, owner, unitPrice));
    }
  }
}
