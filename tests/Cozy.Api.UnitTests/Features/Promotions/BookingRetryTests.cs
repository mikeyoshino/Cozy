namespace Cozy.Api.UnitTests.Features.Promotions;

using Cozy.Contracts.Features.Promotions;
using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Features.Ticketing.PurchaseTicket;
using Cozy.Domain.Features.Gigs;
using Cozy.Domain.Features.Promotions;
using Cozy.Domain.Features.Ticketing;
using Cozy.Infrastructure.Features.Promotions;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed partial class BookingConcurrencyTests
{
  private static readonly IBookingPaymentProvider SimulatedPayments = new DevelopmentBookingPaymentProvider(new ConfigurationBuilder().Build());

  private sealed class HostedCheckout : IBookingPaymentProvider
  {
    public List<PaymentOrder> Starts { get; } = [];
    public Task<ProviderCheckout> StartAsync(PaymentOrder order, CancellationToken cancellationToken)
    {
      Starts.Add(order);
      return Task.FromResult(new ProviderCheckout($"https://example.test/pay/{order.Reference:N}", null));
    }

    public Task<VerifiedPayment?> VerifyAsync(byte[] payload, string? signature, CancellationToken cancellationToken)
      => throw new NotSupportedException();
  }

  [Fact]
  public async Task Legacy_checkout_reuses_a_regular_hold_and_waits_for_verified_payment()
  {
    await using var db = new CozyDbContext(options);
    var gig = Gig.Schedule(id, new DateOnly(2026, 11, 25), new TimeOnly(18, 0), new TimeOnly(22, 0), "Live", [Guid.NewGuid()]);
    var type = TicketType.Create(gig.Id.Value, "Standing", 500, 2);
    db.AddRange(gig, type);
    await db.SaveChangesAsync(ct);
    var key = Guid.NewGuid();
    var command = new PurchaseTicketCommand(type.Id.Value, 2, key);
    var input = new HoldInput(id, null, null, key, 2, type.Id.Value);
    var unavailable = await Run(buyer, s => s.PurchaseTickets(command, ct), new UnconfiguredBookingPaymentProvider());
    Assert.Equal(503, unavailable.Error?.Status);
    Assert.Empty(await db.Tickets.ToArrayAsync(ct));
    var hold = await Run(buyer, s => s.Hold(input, ct));
    var provider = new HostedCheckout();
    var pending = (await Run(buyer, s => s.PurchaseTickets(command, ct), provider)).Value!;
    Assert.Equal(hold.Id, pending.BookingId);
    Assert.Equal(BookingState.Held, pending.State);
    Assert.NotNull(pending.CheckoutUrl);
    Assert.Empty(pending.TicketCodes);
    var retry = (await Run(buyer, s => s.PurchaseTickets(command, ct), provider)).Value!;
    Assert.Equal(pending.CheckoutUrl, retry.CheckoutUrl);
    Assert.Single(provider.Starts);
    Assert.Equal(1, await db.Set<PromotionReservation>().CountAsync(ct));
    Assert.Empty(await db.TicketOrders.ToArrayAsync(ct));
    Assert.Empty(await db.Tickets.ToArrayAsync(ct));

    await Run(buyer, async s => { await s.ApplyPayment(new("event", "txn", hold.Id, id.ToString("N"), 1000, "THB", true), ct); return true; });
    var confirmed = (await Run(buyer, s => s.PurchaseTickets(command, ct))).Value!;
    Assert.Equal(BookingState.Confirmed, confirmed.State);
    Assert.Equal(hold.Id, confirmed.OrderId);
    Assert.Equal(2, confirmed.TicketCodes.Count);
    Assert.Equal(confirmed.TicketCodes, (await Run(buyer, s => s.Hold(input, ct))).TicketCodes);
    Assert.Equal(key, (await db.TicketOrders.SingleAsync(ct)).RequestKey);
    var transferred = await db.Tickets.FirstAsync(ct);
    transferred.List();
    transferred.TransferTo(other);
    await db.SaveChangesAsync(ct);
    Assert.DoesNotContain(transferred.Code, (await Run(buyer, s => s.PurchaseTickets(command, ct))).Value!.TicketCodes);
  }

  [Fact]
  public async Task Historical_ticket_order_replays_without_a_new_hold_or_payment()
  {
    await using var db = new CozyDbContext(options);
    var gig = Gig.Schedule(id, new DateOnly(2026, 11, 25), new TimeOnly(18, 0), new TimeOnly(22, 0), "Live", [Guid.NewGuid()]);
    var type = TicketType.Create(gig.Id.Value, "Standing", 500, 3);
    var key = Guid.NewGuid();
    var historical = TicketOrder.Create(type.Id.Value, buyer, 1, type.Price, requestKey: key);
    historical.MarkPaid();
    historical.MarkIssued();
    type.Reserve(1);
    var ticket = Ticket.Issue(historical.Id.Value, type.Id.Value, buyer, type.Price);
    db.AddRange(gig, type, historical, ticket);
    await db.SaveChangesAsync(ct);
    var command = new PurchaseTicketCommand(type.Id.Value, 1, key);
    var receipt = (await Run(buyer, s => s.PurchaseTickets(command, ct))).Value!;
    Assert.Equal(historical.Id.Value, receipt.OrderId);
    Assert.Null(receipt.BookingId);
    Assert.Equal(ticket.Code, Assert.Single(receipt.TicketCodes));
    Assert.Equal(409, (await Run(buyer, s => s.PurchaseTickets(command with { Quantity = 2 }, ct))).Error!.Status);
    var conflict = await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, s => s.Hold(new(id, null, null, key, 1, type.Id.Value), ct)));
    Assert.Equal(409, conflict.Error.Status);
    Assert.Empty(await db.Set<PromotionReservation>().ToArrayAsync(ct));
  }

  [Fact]
  public async Task Concurrent_order_retries_return_the_same_issued_tickets_and_reject_changed_inputs()
  {
    await using var db = new CozyDbContext(options);
    var gig = Gig.Schedule(id, new DateOnly(2026, 11, 25), new TimeOnly(18, 0), new TimeOnly(22, 0), "Live", [Guid.NewGuid()]);
    var type = TicketType.Create(gig.Id.Value, "Standing", 500, 5);
    var otherType = TicketType.Create(gig.Id.Value, "Balcony", 400, 3);
    db.AddRange(gig, type, otherType);
    await db.SaveChangesAsync(ct);

    var order = new PurchaseTicketCommand(type.Id.Value, 2, Guid.NewGuid());
    var pair = await Task.WhenAll(Run(buyer, s => s.PurchaseTickets(order, ct), SimulatedPayments),
      Run(buyer, s => s.PurchaseTickets(order, ct), SimulatedPayments));
    Assert.All(pair, r => Assert.True(r.IsSuccess));
    Assert.Equal(pair[0].Value!.OrderId, pair[1].Value!.OrderId);
    Assert.Equal(pair[0].Value!.TicketCodes, pair[1].Value!.TicketCodes);
    Assert.Equal(2, await db.Tickets.CountAsync(ct));

    var changedQuantity = await Run(buyer, s => s.PurchaseTickets(order with { Quantity = 1 }, ct));
    var changedType = await Run(buyer, s => s.PurchaseTickets(order with { TicketTypeId = otherType.Id.Value }, ct));
    Assert.Equal(409, changedQuantity.Error!.Status);
    Assert.Equal(409, changedType.Error!.Status);
    var secondBuyer = await Run(other, s => s.PurchaseTickets(order, ct), SimulatedPayments);
    Assert.True(secondBuyer.IsSuccess);
    Assert.NotEqual(pair[0].Value!.OrderId, secondBuyer.Value!.OrderId);
    Assert.Equal(4, await db.Tickets.CountAsync(ct));
  }

  [Fact]
  public async Task Regular_ticket_hold_and_ordinary_sale_compete_for_the_final_ticket()
  {
    await using var db = new CozyDbContext(options);
    var gig = Gig.Schedule(id, new DateOnly(2026, 11, 25), new TimeOnly(18, 0), new TimeOnly(22, 0), "Live", [Guid.NewGuid()]);
    var type = TicketType.Create(gig.Id.Value, "Standing", 500, 1);
    db.AddRange(gig, type);
    await db.SaveChangesAsync(ct);
    var input = new HoldInput(id, null, null, Guid.NewGuid(), TicketTypeId: type.Id.Value);
    var listed = Assert.Single(await Run(other, s => s.AvailableTickets(id, ct)));
    Assert.Equal(gig.Title, listed.GigTitle);
    Assert.Equal(gig.StartsAtUtc, listed.StartsAtUtc);
    var first = await Run(buyer, s => s.Hold(input, ct));
    Assert.Equal(500, first.Price);
    Assert.Equal(0, Assert.Single(await Run(other, s => s.AvailableTickets(id, ct))).Available);
    Assert.Equal(first.Id, (await Run(buyer, s => s.Hold(input, ct))).Id);
    Assert.Equal(409, (await Assert.ThrowsAsync<CommerceException>(() => Run(buyer,
      s => s.Hold(input with { TicketTypeId = Guid.NewGuid() }, ct)))).Error.Status);
    Assert.Empty(await db.Tickets.ToArrayAsync(ct));
    Assert.Equal(409, (await Run(other, s => s.PurchaseTickets(new(type.Id.Value, 1), ct))).Error!.Status);
    clock.Time = first.ExpiresAt;
    Assert.Equal(1, Assert.Single(await Run(other, s => s.AvailableTickets(id, ct))).Available);
    Assert.Equal(BookingState.Expired, (await Run(buyer, s => s.Hold(input, ct))).State);
    var expiredSale = await Run(buyer, s => s.PurchaseTickets(new(type.Id.Value, 1, input.RequestKey), ct));
    Assert.Equal(409, expiredSale.Error?.Status);
    async Task<BookingItem?> RaceHold()
    {
      try { return await Run(buyer, s => s.Hold(input with { RequestKey = Guid.NewGuid() }, ct)); }
      catch (CommerceException e) when (e.Error.Status == 409) { return null; }
    }
    var hold = RaceHold();
    var sale = Run(other, s => s.PurchaseTickets(new(type.Id.Value, 1), ct), SimulatedPayments);
    await Task.WhenAll(hold, sale);
    var winner = await hold;
    Assert.NotEqual(winner != null, (await sale).IsSuccess);
    if (winner != null)
    {
      var payment = new VerifiedPayment("captured", "txn", winner.Id, id.ToString("N"), winner.Price, "THB", true);
      await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Run(buyer, async s => { await s.ApplyPayment(payment, ct); return true; })));
    }
    Assert.Equal(1, await db.Tickets.CountAsync(ct));
    Assert.Equal(1, (await db.TicketTypes.AsNoTracking().SingleAsync(ct)).Sold);
  }

  [Fact]
  public async Task Closed_ticket_sales_show_zero_available_and_reject_holds()
  {
    clock.Time = new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
    await using var db = new CozyDbContext(options);
    var gig = Gig.Schedule(id, new DateOnly(2026, 11, 25), new TimeOnly(18, 0), new TimeOnly(22, 0), "Live", [Guid.NewGuid()]);
    var type = TicketType.Create(gig.Id.Value, "Standing", 500, 20);
    db.AddRange(gig, type);
    await db.SaveChangesAsync(ct);
    var listed = Assert.Single(await Run(other, s => s.AvailableTickets(id, ct)));
    Assert.Equal(0, listed.Available);
    var attempt = await Assert.ThrowsAsync<CommerceException>(() => Run(buyer,
      s => s.Hold(new(id, null, null, Guid.NewGuid(), TicketTypeId: type.Id.Value), ct)));
    Assert.Equal(409, attempt.Error.Status);
  }

  [Fact]
  public async Task Regular_ticket_checkout_issues_quantity_once_for_repeated_capture_events()
  {
    await using var db = new CozyDbContext(options);
    var gig = Gig.Schedule(id, new DateOnly(2026, 11, 25), new TimeOnly(18, 0), new TimeOnly(22, 0), "Live", [Guid.NewGuid()]);
    var type = TicketType.Create(gig.Id.Value, "Standing", 500, 3);
    db.AddRange(gig, type);
    await db.SaveChangesAsync(ct);
    var held = await Run(buyer, s => s.Hold(new(id, null, null, Guid.NewGuid(), 2, type.Id.Value), ct));
    Assert.Equal(1000m, held.Price);
    Assert.Equal(1, Assert.Single(await Run(other, s => s.AvailableTickets(id, ct))).Available);
    var provider = new HostedCheckout();
    var checkout = await Run(buyer, s => s.Checkout(held.Id, ct), provider);
    Assert.Equal(BookingState.Held, checkout.State);
    Assert.Empty(await db.Tickets.ToArrayAsync(ct));
    var payment = new VerifiedPayment("capture", "txn", held.Id, id.ToString("N"), 1000, "THB", true);
    async Task Capture(string eventId) => await Run(buyer, async s =>
    {
      await s.ApplyPayment(payment with { EventId = eventId }, ct);
      return true;
    });
    await Task.WhenAll(Capture("first"), Capture("second"));
    Assert.Equal(BookingState.Confirmed, (await Run(buyer, s => s.Checkout(held.Id, ct), provider)).State);
    Assert.Single(provider.Starts);
    Assert.Equal(1, await db.TicketOrders.CountAsync(ct));
    Assert.Equal(2, await db.Tickets.CountAsync(ct));
    Assert.Equal(1, Assert.Single(await Run(other, s => s.AvailableTickets(id, ct))).Available);
    var issued = await db.Tickets.OrderBy(t => t.Code).ToArrayAsync(ct);
    var passCodes = issued.Select(t => t.Code).ToArray();
    Assert.Equal(passCodes, (await Run(buyer, s => s.MyBooking(held.Id, ct))).TicketCodes);
    Assert.Equal(passCodes, Assert.Single(await Run(buyer, s => s.MyBookings(ct))).TicketCodes);

    var unrelated = TicketOrder.Create(type.Id.Value, buyer, 1, type.Price);
    db.AddRange(unrelated, Ticket.Issue(unrelated.Id.Value, type.Id.Value, buyer, type.Price));
    issued[0].List();
    issued[0].TransferTo(other);
    await db.SaveChangesAsync(ct);
    Assert.Equal(new[] { issued[1].Code }, (await Run(buyer, s => s.MyBooking(held.Id, ct))).TicketCodes);
    Assert.Empty(await Run(other, s => s.MyBookings(ct)));
  }

  [Fact]
  public async Task Checkout_after_cancellation_releases_the_hold_before_starting_a_payment()
  {
    await using var db = new CozyDbContext(options);
    var gig = Gig.Schedule(id, new DateOnly(2026, 11, 25), new TimeOnly(18, 0), new TimeOnly(22, 0), "Live", [Guid.NewGuid()]);
    db.Add(gig);
    await db.SaveChangesAsync(ct);
    var now = clock.Time;
    var table = await Run(staff, s => s.SaveInventory(id, null, new("A1", "Main", 4, 250, now, now.AddHours(1), true, gig.Id.Value), ct));
    var held = await Run(buyer, s => s.Hold(new(id, null, table.Id, Guid.NewGuid()), ct));
    gig.Cancel();
    await db.SaveChangesAsync(ct);
    var provider = new HostedCheckout();
    var checkout = await Run(buyer, s => s.Checkout(held.Id, ct), provider);
    Assert.Equal(BookingState.Expired, checkout.State);
    Assert.Empty(provider.Starts);
  }

  [Fact]
  public async Task Checkout_retry_recovers_the_existing_hosted_payment_session()
  {
    var now = clock.Time;
    var table = await Run(staff, s => s.SaveInventory(id, null, new("A1", "Main", 4, 250, now, now.AddHours(1), true), ct));
    var booking = await Run(buyer, s => s.Hold(new(id, null, table.Id, Guid.NewGuid()), ct));
    var provider = new HostedCheckout();
    var started = await Run(buyer, s => s.Checkout(booking.Id, ct), provider);
    var retry = await Run(buyer, s => s.Checkout(booking.Id, ct), provider);
    Assert.Equal(started.CheckoutUrl, retry.CheckoutUrl);
    Assert.NotNull(retry.CheckoutUrl);
    Assert.Equal(booking.Id, Assert.Single(provider.Starts).Reference);
  }

  [Fact]
  public async Task A_discounted_table_hold_expires_when_its_session_ends()
  {
    var now = clock.Time;
    var end = now.AddMinutes(2);
    var table = await Run(staff, s => s.SaveInventory(id, null, new("A1", "Main", 4, 250, now.AddHours(-1), end, true), ct));
    var terms = new PromotionInput("Offer", "Description", OfferKind.Percent, 10, "Terms", "Venue",
      now.AddMinutes(-1), now.AddHours(1), now.AddMinutes(-10), now.AddHours(1), 1, 1, "Main");
    var template = await Run(staff, s => s.SavePromotion(id, null, terms, ct));
    var deal = await Run(staff, s => s.Activate(id, new(template.Id, template.Details.Version, 1, now.AddMinutes(30), Guid.NewGuid()), false, ct));
    var held = await Run(buyer, s => s.Hold(new(id, deal.Id, table.Id, Guid.NewGuid()), ct));
    Assert.Equal(end.AddTicks(-(end.Ticks % TimeSpan.TicksPerMicrosecond)), held.ExpiresAt);
    clock.Time = end;
    var provider = new HostedCheckout();
    Assert.Equal(BookingState.Expired, (await Run(buyer, s => s.Checkout(held.Id, ct), provider)).State);
    Assert.Empty(provider.Starts);
  }
}
