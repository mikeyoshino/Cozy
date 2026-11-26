namespace Cozy.Api.UnitTests.Features.Promotions;

using Cozy.Application.Abstractions;
using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Gigs;
using Cozy.Domain.Features.Promotions;
using Cozy.Domain.Features.Ticketing;
using Cozy.Domain.Features.Venues;
using Cozy.Infrastructure.Features.Promotions;
using Cozy.Infrastructure.Features.Artists;
using Cozy.Infrastructure.Features.Gigs;
using Cozy.Infrastructure.Persistence;
using Cozy.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

/// <summary>COZY_TEST_POSTGRES supplies a test login with CREATEDB. Each run migrates its own database.</summary>
public sealed partial class BookingConcurrencyTests : IAsyncLifetime
{
  private sealed class Clock : TimeProvider
  {
    public DateTimeOffset Time { get; set; } = new DateTimeOffset(2026, 11, 24, 13, 0, 0, TimeSpan.Zero).AddTicks(3);
    public override DateTimeOffset GetUtcNow() => Time;
  }

  private sealed record Actor(Guid UserId, Guid Venue, Guid Staff) : ICurrentUser, IClubAccess
  {
    public string Role => UserId == Staff ? "Store" : "Customer";
    public bool IsAuthenticated => true;
    public Task<bool> HasPermissionAsync(Guid userId, Guid venueId, ClubPermission permission, CancellationToken ct)
      => Task.FromResult(venueId == Venue && userId == Staff);

    public Task<bool> HasAnyPermissionAsync(Guid userId, Guid venueId, IReadOnlyList<ClubPermission> permissions, CancellationToken ct)
      => Task.FromResult(permissions.Count > 0 && venueId == Venue && userId == Staff);
  }

  private readonly Clock clock = new();
  private readonly Guid staff = Guid.NewGuid(), buyer = Guid.NewGuid(), other = Guid.NewGuid();
  private Guid id;
  private DbContextOptions<CozyDbContext> options = null!;
  private CancellationToken ct => TestContext.Current.CancellationToken;

  public async ValueTask InitializeAsync()
  {
    var connection = Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES");
    Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set COZY_TEST_POSTGRES to exercise real PostgreSQL transactions.");
    var source = new NpgsqlConnectionStringBuilder(connection) { Database = $"booking_test_{Guid.NewGuid():N}", Pooling = false };
    options = new DbContextOptionsBuilder<CozyDbContext>().UseNpgsql(source.ConnectionString, p => p.EnableRetryOnFailure()).Options;
    await using var db = new CozyDbContext(options);
    await db.Database.MigrateAsync(ct);
    var venue = Venue.Create("Club", "Address", 13, 100, staff, [Guid.NewGuid()]);
    id = venue.Id.Value;
    db.Add(venue);
    await db.SaveChangesAsync(ct);
  }

  public async ValueTask DisposeAsync()
  {
    if (options is null)
    {
      return;
    }

    await using var db = new CozyDbContext(options);
    await db.Database.EnsureDeletedAsync(CancellationToken.None);
  }

  private async Task<T> Run<T>(Guid user, Func<CommerceService, Task<T>> op, IBookingPaymentProvider? payments = null)
  {
    await using var db = new CozyDbContext(options);
    var actor = new Actor(user, id, staff);
    return await op(new CommerceService(db, new CommerceRepository(db), new PostgresTransactionLocks(db), actor, actor, clock,
      new ArtistImageStore(new ConfigurationManager()), payments));
  }

  [Fact]
  public async Task Parallel_transactions_share_stock_release_once_and_reconcile_late_money()
  {
    var now = clock.Time;
    var table = await Run(staff, s => s.SaveInventory(id, null, new("A1", "Main", 4, 1200,
      now.AddHours(-1).ToOffset(TimeSpan.FromHours(7)), now.AddHours(3).ToOffset(TimeSpan.FromHours(7)), true), ct));
    var terms = new PromotionInput("Happy hour", "Main floor", OfferKind.Percent, 25, "Arrive before 23:00", "Venue",
      now.AddMinutes(-1), now.AddHours(1), now.AddHours(-1), now.AddHours(3), 1, 1, "VIP");
    var draft = await Run(staff, s => s.SavePromotion(id, null, terms, ct));
    var activation = new ActivateOffer(draft.Id, draft.Details.Version, 1, now.AddMinutes(55), Guid.NewGuid());
    var unavailable = await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.Activate(id, activation, false, ct)));
    Assert.Contains("inventory", unavailable.Fields!.Keys);
    var updated = await Run(staff, s => s.SavePromotion(id, draft.Id, draft.Details with { Zone = "Main" }, ct));
    activation = activation with { Version = updated.Details.Version };
    var openings = await Task.WhenAll(Run(staff, s => s.Activate(id, activation, false, ct)),
      Run(staff, s => s.Activate(id, activation, false, ct)));
    Assert.Equal(openings[0].Id, openings[1].Id);
    Guid deal = openings[0].Id;
    var impression = new EngagementInput(EngagementKind.Impression, Guid.NewGuid(), null);
    async Task<bool> Track(EngagementInput input) => await Run(buyer, async s => { await s.Track(deal, input, ct); return true; });
    await Task.WhenAll(Track(impression), Track(impression with { EventId = Guid.NewGuid() }));
    var click = impression with { Kind = EngagementKind.Click, EventId = Guid.NewGuid() };
    await Task.WhenAll(Track(click), Track(click));
    var requests = new[] { new HoldInput(id, deal, table.Id, Guid.NewGuid()), new HoldInput(id, null, table.Id, Guid.NewGuid()) };
    async Task<BookingItem?> Compete(Guid user, HoldInput input)
    {
      try { return await Run(user, s => s.Hold(input, ct)); }
      catch (CommerceException ex) when (ex.Error.Status == 409) { return null; }
    }
    var race = await Task.WhenAll(Compete(buyer, requests[0]), Compete(other, requests[1]));
    var first = Assert.Single(race.OfType<BookingItem>());
    var liveTable = Assert.Single(await Run(staff, s => s.Inventory(id, ct, currentOnly: true)));
    Assert.True(liveTable.Reserved);
    Assert.False(liveTable.Available);
    int winner = Array.FindIndex(race, x => x != null);
    Guid owner = winner == 0 ? buyer : other;
    var retry = await Run(owner, s => s.Hold(requests[winner], ct));
    Assert.Equal(first.Id, retry.Id);
    await Assert.ThrowsAsync<CommerceException>(() => Run(owner, s => s.Hold(requests[winner] with { Quantity = 2 }, ct)));

    clock.Time = now.AddMinutes(11);
    var fresh = new HoldInput(id, deal, table.Id, Guid.NewGuid());
    var same = await Task.WhenAll(Run(buyer, s => s.Hold(fresh, ct)), Run(buyer, s => s.Hold(fresh, ct)));
    Assert.Equal(same[0].Id, same[1].Id);
    Assert.Equal(900m, same[0].Price);
    async Task<bool> Pay(VerifiedPayment notice)
      => await Run(buyer, async s => { await s.ApplyPayment(notice, ct); return true; });
    var late = new VerifiedPayment("late", "p-late", first.Id, id.ToString("N"), first.Price, "THB", true);
    await Pay(late);
    await Pay(late with { EventId = "another-notice-for-late-payment" });
    Assert.Equal(BookingState.Reconciliation, (await Run(owner, s => s.MyBooking(first.Id, ct))).State);
    var capture = new VerifiedPayment("capture", "p-success", same[0].Id, id.ToString("N"), 900m, "THB", true);
    await Pay(capture with { EventId = "wrong", Recipient = "wrong-recipient" });
    Assert.Null((await Run(buyer, s => s.MyBooking(same[0].Id, ct))).BenefitCode);
    await Task.WhenAll(Pay(capture), Pay(capture));
    await Pay(capture with { EventId = "older-failure", Paid = false });
    var paid = await Run(buyer, s => s.MyBooking(same[0].Id, ct));
    Assert.Equal(BookingState.Confirmed, paid.State);
    Assert.NotNull(paid.BenefitCode);
    Assert.Contains((await Run(buyer, s => s.MyBookings(ct))), x => x.Id == paid.Id && x.BenefitCode == paid.BenefitCode);
    await Assert.ThrowsAsync<CommerceException>(() => Run(other, s => s.MyBooking(paid.Id, ct)));
    await Run(staff, s => s.Change(id, deal, "end", new(openings[0].Version, Guid.NewGuid()), ct));
    Assert.Equal(openings[0], await Run(staff, s => s.Activate(id, activation, false, ct)));
    await Run(staff, s => s.SavePromotion(id, draft.Id, updated.Details with { Terms = "New conditions" }, ct));
    var use = new BenefitCode(paid.BenefitCode);
    await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.FindBenefit(Guid.NewGuid(), use, true, ct)));
    var scans = await Task.WhenAll(Run(staff, s => s.FindBenefit(id, use, true, ct)), Run(staff, s => s.FindBenefit(id, use, true, ct)));
    Assert.Equal(scans[0].RedeemedAt, scans[1].RedeemedAt);
    Assert.Single(scans, x => x.AlreadyRedeemed);
    Assert.Contains("Arrive before", scans[0].Terms);
    Assert.Equal(staff, scans[0].RedeemedBy);
    var report = Assert.Single(await Run(staff, s => s.Reports(id, now.AddMinutes(-1), clock.Time.AddMinutes(1), ct)));
    Assert.Equal(1, report.Confirmed);
    Assert.Equal(1, report.Redeemed);
    Assert.Equal(1, report.Viewers);
    Assert.Equal(1, report.Clicks);

    await using var check = new CozyDbContext(options);
    Assert.Equal(1, await check.Set<BookingBenefit>().CountAsync(ct));
    Assert.Equal(1, await check.Set<Redemption>().CountAsync(ct));
    Assert.Equal(2, await check.Set<ProviderReceipt>().CountAsync(r => r.NeedsReconciliation, ct));

    var gig = Gig.Schedule(id, DateOnly.FromDateTime(clock.Time.UtcDateTime).AddDays(1), new TimeOnly(18, 0),
      new TimeOnly(23, 0), "Live", [Guid.NewGuid()]);
    var ticket = TicketType.Create(gig.Id.Value, "Standing", 500, 1);
    check.AddRange(gig, ticket);
    await check.SaveChangesAsync(ct);
    var ticketPromo = await Run(staff, s => s.SavePromotion(id, null, terms with { Zone = null, TicketTypeId = ticket.Id.Value }, ct));
    var ticketDeal = await Run(staff, s => s.Activate(id, activation with
    {
      PromotionId = ticketPromo.Id,
      Version = ticketPromo.Details.Version,
      RequestKey = Guid.NewGuid()
    }, false, ct));
    var ticketHold = new HoldInput(id, ticketDeal.Id, null, Guid.NewGuid());
    var held = await Run(buyer, s => s.Hold(ticketHold, ct));
    Assert.Equal(1, (await check.TicketTypes.AsNoTracking().SingleAsync(ct)).Sold);
    await Pay(new("failed", "failed-payment", held.Id, id.ToString("N"), held.Price, "THB", false));
    Assert.Equal(0, (await check.TicketTypes.AsNoTracking().SingleAsync(ct)).Sold);
    var heldAgain = await Run(buyer, s => s.Hold(ticketHold with { RequestKey = Guid.NewGuid() }, ct));
    var success = new VerifiedPayment("ticket", "ticket-payment", heldAgain.Id, id.ToString("N"), heldAgain.Price, "THB", true);
    await Task.WhenAll(Pay(success), Pay(success));
    Assert.Equal(1, await check.Tickets.CountAsync(ct));
    Assert.Equal(1, (await check.TicketTypes.AsNoTracking().SingleAsync(ct)).Sold);

    // A regular purchase can consume the final ticket immediately at hold expiry. The
    // expiry worker and a simultaneous late capture must never release that ticket twice.
    var balcony = TicketType.Create(gig.Id.Value, "Balcony", 400, 1);
    check.Add(balcony);
    await check.SaveChangesAsync(ct);
    var balconyPromo = await Run(staff, s => s.SavePromotion(id, null, terms with { Zone = null, TicketTypeId = balcony.Id.Value }, ct));
    var balconyDeal = await Run(staff, s => s.Activate(id, activation with
    {
      PromotionId = balconyPromo.Id,
      Version = balconyPromo.Details.Version,
      RequestKey = Guid.NewGuid()
    }, false, ct));
    var expiring = await Run(buyer, s => s.Hold(new(id, balconyDeal.Id, null, Guid.NewGuid()), ct));
    clock.Time = expiring.ExpiresAt;
    var normalSale = Run(other, s => s.PurchaseTickets(new(balcony.Id.Value, 1), ct), SimulatedPayments);
    await Task.WhenAll(normalSale, Pay(new("late-ticket", "late-seat", expiring.Id, id.ToString("N"), expiring.Price, "THB", true)),
      Run(staff, async s => { await s.ExpirePending(ct); return true; }));
    var sale = await normalSale;
    Assert.True(sale.IsSuccess);
    Assert.Single(sale.Value!.TicketCodes);
    Assert.Equal(BookingState.Reconciliation, (await Run(buyer, s => s.MyBooking(expiring.Id, ct))).State);
    Assert.Equal(1, await check.Tickets.CountAsync(t => t.TicketTypeId == balcony.Id.Value, ct));

    PerformanceFollowUp Change(int version, string kind = "ScheduleChange", Guid? scope = null)
      => new()
      {
        VenueId = scope ?? id,
        UserId = buyer,
        ReservationId = Guid.NewGuid(),
        GigId = gig.Id.Value,
        Version = version,
        CreatedAt = clock.Time,
        Kind = kind
      };
    check.Add(Change(1));
    await check.SaveChangesAsync(ct);
    Assert.Empty(await Run(buyer, s => s.Inbox(ct)));
    clock.Time = clock.Time.AddSeconds(1);
    var pref = await Run(buyer, s => s.SetPreference(id, new(true, 0), ct));
    Assert.Empty(await Run(buyer, s => s.Inbox(ct)));
    check.AddRange(Change(2), Change(2), Change(3, scope: Guid.NewGuid()));
    await check.SaveChangesAsync(ct);
    var inboxes = await Task.WhenAll(Run(buyer, s => s.Inbox(ct)), Run(buyer, s => s.Inbox(ct)));
    var notice = Assert.Single(inboxes[0]);
    Assert.Equal(notice.Id, Assert.Single(inboxes[1]).Id);
    Assert.Equal(2, notice.PerformanceVersion);
    Assert.Empty(await Run(other, s => s.Inbox(ct)));
    await Assert.ThrowsAsync<CommerceException>(() => Run(other, s => s.MarkRead(notice.Id, ct)));
    Assert.NotNull((await Run(buyer, s => s.MarkRead(notice.Id, ct))).ReadAt);
    check.Add(Change(3));
    await check.SaveChangesAsync(ct);
    Assert.Single(await Run(buyer, s => s.Inbox(ct)));
    clock.Time = clock.Time.AddMinutes(15);
    Assert.Equal(2, (await Run(buyer, s => s.Inbox(ct))).Length);
    check.Add(Change(4, "CancellationReview"));
    await check.SaveChangesAsync(ct);
    Assert.Equal(3, (await Run(buyer, s => s.Inbox(ct))).Length);
    await Run(buyer, s => s.SetPreference(id, new(false, pref.Version), ct));
    clock.Time = clock.Time.AddHours(1);
    check.Add(Change(5));
    await check.SaveChangesAsync(ct);
    Assert.Equal(3, (await Run(buyer, s => s.Inbox(ct))).Length);
  }
}
