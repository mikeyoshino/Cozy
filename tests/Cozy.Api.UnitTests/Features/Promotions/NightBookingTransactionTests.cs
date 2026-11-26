namespace Cozy.Api.UnitTests.Features.Promotions;

using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Gigs;
using Cozy.Domain.Features.Promotions;
using Cozy.Infrastructure.Features.Promotions;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed partial class BookingConcurrencyTests
{
  private sealed class LostCheckoutResponse : IBookingPaymentProvider
  {
    public HashSet<Guid> Sessions { get; } = [];
    public Task<ProviderCheckout> StartAsync(PaymentOrder order, CancellationToken cancellationToken)
    {
      if (Sessions.Add(order.Reference))
        throw new TimeoutException("The provider created a session before the connection was lost.");
      return Task.FromResult(new ProviderCheckout($"https://example.test/checkout/{order.Reference:N}", null));
    }
    public Task<VerifiedPayment?> VerifyAsync(byte[] payload, string? signature, CancellationToken cancellationToken)
      => throw new NotSupportedException();
  }

  private sealed class NativeQrProvider : IBookingPaymentProvider
  {
    public int Calls { get; private set; }
    public Task<ProviderCheckout> StartAsync(PaymentOrder order, CancellationToken cancellationToken)
    {
      Calls++;
      Assert.Equal("PromptPay", order.Method);
      Assert.Equal("guest@example.com", order.Email);
      return Task.FromResult(new ProviderCheckout(null, null, "000201qr", "pi_native"));
    }
    public Task<VerifiedPayment?> VerifyAsync(byte[] payload, string? signature, CancellationToken cancellationToken)
    {
      throw new NotSupportedException();
    }
  }

  [Fact]
  public async Task Native_qr_is_durable_and_checkout_cannot_change_method_or_email()
  {
    var (intent, rules) = await TicketNight();
    var held = await Run(buyer, service => service.Hold(intent, ct));
    var input = new BookingCheckoutInput("Guest", rules.PolicyVersion, true, "PromptPay", "guest@example.com");
    var provider = new NativeQrProvider();
    var first = await Run(buyer, service => service.Checkout(held.Id, input, ct), provider);
    Assert.Equal("000201qr", first.PaymentQrData);
    Assert.Null(first.CheckoutUrl);
    var retry = await Run(buyer, service => service.Checkout(held.Id, input, ct), provider);
    Assert.Equal(first.PaymentQrData, retry.PaymentQrData);
    Assert.Equal(1, provider.Calls);
    await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, service => service.Checkout(held.Id, input with { PaymentMethod = "Hosted" }, ct), provider));
    await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, service => service.Checkout(held.Id, input with { PaymentEmail = "other@example.com" }, ct), provider));
    clock.Time = held.ExpiresAt.AddSeconds(1);
    await Run(buyer, async service =>
    {
      await service.ApplyPayment(new("evt_native_late", "pi_native", held.Id, id.ToString("N"), held.Price, "THB", true), ct);
      return true;
    });
    var late = await Run(buyer, service => service.MyBooking(held.Id, ct));
    Assert.Equal(BookingState.Reconciliation, late.State);
    Assert.Null(late.PaymentQrData);
  }

  private async Task<(HoldInput Hold, BookingSettings Settings)> TicketNight()
  {
    var date = new DateOnly(2026, 11, 27);
    await using var db = new CozyDbContext(options);
    var gig = Gig.Schedule(id, date, new TimeOnly(19, 0), new TimeOnly(23, 0), "Friday live", [Guid.NewGuid()]);
    db.Add(gig);
    await db.SaveChangesAsync(ct);
    var settings = await Run(staff, s => s.SaveBookingSettings(id, BookingSettings.Default with
    {
      WeeklyHours = [new(date.DayOfWeek, new(new(17, 0), new(2, 0)))],
      PolicyText = "Show your ticket at entry."
    }, ct));
    await Run(staff, s => s.SaveBookingTier(id, gig.Id.Value, null,
      new("General", "Main", 500, 4, 3, clock.Time.AddDays(-1), gig.EndsAtUtc), ct));
    await Run(staff, s => s.SaveBookingTier(id, gig.Id.Value, null,
      new("Front", "Stage", 750, 1, 1, clock.Time.AddDays(-1), gig.EndsAtUtc), ct));
    await Run(staff, s => s.SaveBookingNight(id, date, new(0, true, null, [BookingProductKind.Tickets]), ct));
    var catalog = await Run(buyer, s => s.BookingOptions(id, date, null, ct));
    var lines = Assert.Single(catalog.Events).Tiers.Select(t =>
      new BookingTicketLineInput(t.TicketTypeId, t.Name == "General" ? 2 : 1, t.SelectionVersion)).ToArray();
    return (new(id, null, null, Guid.NewGuid(), ServiceDate: date, ProductKind: BookingProductKind.Tickets,
      GigId: gig.Id.Value, TicketLines: lines), settings);
  }

  [Fact]
  public async Task Mixed_tiers_freeze_one_price_and_issue_only_after_consented_capture()
  {
    var (intent, rules) = await TicketNight();
    var held = await Run(buyer, s => s.Hold(intent, ct));
    Assert.Equal(1750m, held.Money!.PayNow);
    Assert.Equal(2, held.Lines!.Count);
    Assert.Equal(0m, held.PaidAmount);
    var replay = await Run(buyer, s => s.Hold(intent with { TicketLines = intent.TicketLines!.Reverse().ToArray() }, ct));
    Assert.Equal(held.Id, replay.Id);
    var conflict = await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, s => s.Hold(intent with { ServiceDate = intent.ServiceDate!.Value.AddDays(1) }, ct)));
    Assert.Equal((int)BookingErrorCode.RequestKeyConflict, conflict.Error.Code);
    await Assert.ThrowsAsync<CommerceException>(() => Run(other, s => s.Hold(intent with { RequestKey = Guid.NewGuid() }, ct)));
    await using var db = new CozyDbContext(options);
    Assert.Equal(3, await db.TicketTypes.SumAsync(t => t.Sold, ct));
    await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, s => s.Checkout(held.Id, ct)));
    var consent = new BookingCheckoutInput("  Alex  ", rules.PolicyVersion, true);
    var hosted = new HostedCheckout();
    var started = await Run(buyer, s => s.Checkout(held.Id, consent, ct), hosted);
    Assert.Equal("Alex", started.BookingName);
    Assert.Equal("Processing", started.PaymentState);
    Assert.Equal(held.Id, Assert.Single(hosted.Starts).Reference);
    await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, s => s.Checkout(held.Id, consent with { BookingName = "Other" }, ct), hosted));
    await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, s => s.ReleaseHold(held.Id, ct)));
    Assert.Equal(started.CheckoutUrl, (await Run(buyer, s => s.Checkout(held.Id, consent, ct), hosted)).CheckoutUrl);
    using var client = new HttpClient();
    var stripe = StripeBookingPaymentTests.Adapter(client);
    async Task<bool> Capture(string eventId, bool signed = true) => await Run(buyer, async s =>
    {
      var raw = StripeBookingPaymentTests.SessionEvent(held.Id, id.ToString("N"), "paid", eventId, 175000);
      var signature = signed ? StripeBookingPaymentTests.Sign(raw, DateTimeOffset.UtcNow.ToUnixTimeSeconds()) : null;
      await s.Callback(raw, signature, ct);
      return true;
    }, stripe);
    await Assert.ThrowsAsync<CommerceException>(() => Capture("invalid", false));
    Assert.Empty(await db.Set<ProviderReceipt>().ToArrayAsync(ct));
    await Task.WhenAll(Capture("night-a"), Capture("night-b"));
    var receipt = Assert.Single(await Run(buyer, s => s.MyBookings(ct, limit: 1)));
    Assert.Null(receipt.BenefitCode);
    Assert.Equal(1750m, receipt.PaidAmount);
    Assert.Equal(3, receipt.TicketCodes!.Distinct().Count());
    Assert.Equal(1, await db.Set<BookingPaymentAttempt>().CountAsync(ct));
    Assert.Equal(2, await db.TicketOrders.CountAsync(ct));
    Assert.Equal(2, await db.Set<BookingLine>().CountAsync(l => l.OrderId != null, ct));
  }

  [Fact]
  public async Task Retrying_after_a_lost_provider_response_keeps_the_original_checkout_consent_and_session()
  {
    var (intent, rules) = await TicketNight();
    var held = await Run(buyer, s => s.Hold(intent, ct));
    var consent = new BookingCheckoutInput("Alex", rules.PolicyVersion, true);
    var provider = new LostCheckoutResponse();
    await Assert.ThrowsAsync<TimeoutException>(() => Run(buyer, s => s.Checkout(held.Id, consent, ct), provider));
    Assert.Equal("Processing", (await Run(buyer, s => s.MyBooking(held.Id, ct))).PaymentState);
    await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, s => s.ReleaseHold(held.Id, ct)));
    var recovered = await Run(buyer, s => s.Checkout(held.Id, consent, ct), provider);
    Assert.NotNull(recovered.CheckoutUrl);
    Assert.Equal(held.Id, Assert.Single(provider.Sessions));
    await using var db = new CozyDbContext(options);
    Assert.Equal(1, await db.Set<BookingPaymentAttempt>().CountAsync(ct));
  }

  [Fact]
  public async Task Released_and_expired_multi_tier_holds_return_all_units_once_and_late_money_preserves_the_next_buyer()
  {
    var (intent, rules) = await TicketNight();
    var first = await Run(buyer, s => s.Hold(intent, ct));
    Assert.Equal(BookingState.Released, (await Run(buyer, s => s.ReleaseHold(first.Id, ct))).State);
    Assert.Equal(BookingState.Released, (await Run(buyer, s => s.ReleaseHold(first.Id, ct))).State);
    var second = await Run(buyer, s => s.Hold(intent with { RequestKey = Guid.NewGuid() }, ct));
    await Run(buyer, s => s.Checkout(second.Id, new("Alex", rules.PolicyVersion, true), ct), new HostedCheckout());
    clock.Time = second.ExpiresAt;
    var third = await Run(other, s => s.Hold(intent with { RequestKey = Guid.NewGuid() }, ct));
    await Run(buyer, async s =>
    {
      await s.ApplyPayment(new("late", "captured", second.Id, id.ToString("N"), second.Price, "THB", true), ct);
      return true;
    });
    Assert.Equal(BookingState.Reconciliation, (await Run(buyer, s => s.MyBooking(second.Id, ct))).State);
    Assert.Equal(BookingState.Held, (await Run(other, s => s.MyBooking(third.Id, ct))).State);
    await using var db = new CozyDbContext(options);
    Assert.Equal(3, await db.TicketTypes.SumAsync(t => t.Sold, ct));
    Assert.Empty(await db.Tickets.ToArrayAsync(ct));
    Assert.True((await db.Set<ProviderReceipt>().SingleAsync(ct)).NeedsReconciliation);
  }
}
