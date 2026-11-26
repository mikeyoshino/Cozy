namespace Cozy.Api.UnitTests.Features.Promotions;

using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Gigs;
using Cozy.Domain.Features.Promotions;
using Cozy.Infrastructure.Features.Venues;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed partial class BookingConcurrencyTests
{
  private static readonly DateOnly Friday = new(2026, 11, 27);
  private Task<BookingSettings> ConfigureRules()
    => Run(staff, s => s.SaveBookingSettings(id, BookingSettings.Default with
    {
      WeeklyHours = Enum.GetValues<DayOfWeek>().Select(d => new WeeklyBookingHours(d, new(new(18, 0), new(2, 0)))).ToArray(),
      PolicyText = "Bring your booking reference."
    }, ct));

  private async Task<FloorPlanDetails> SaveFloor(FloorPlanDetails floor)
  {
    await using var db = new CozyDbContext(options);
    var actor = new Actor(staff, id, staff);
    var service = new FloorPlanService(db, actor, actor, new PostgresTransactionLocks(db));
    var result = await service.SaveAsync(id, floor.Id, floor, ct);
    Assert.True(result.IsSuccess);
    return result.Value!;
  }

  private Task<FloorPlanDetails> NewFloor() => SaveFloor(new(Guid.NewGuid(), "Main",
    [new(1, "T01"), new(2, "Stage") { Kind = "stage", X = 140, Y = 34, DisplayWidth = 620, DisplayHeight = 68 }], 0));

  private static GenerateInventory Generate(FloorPlanDetails plan, DateOnly first, DateOnly last)
    => new(Guid.NewGuid(), plan.PlanRevisionId!.Value, first, last, Enum.GetValues<DayOfWeek>(),
      [new(plan.Tables[0].TableId!.Value, "Main", 4, BookingPriceBasis.MinimumSpend, 2000, 600)], false);

  [Fact]
  public async Task Night_catalog_pins_stable_floor_generates_once_and_projects_the_service_calendar()
  {
    var rules = await ConfigureRules();
    var stale = await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.SaveBookingSettings(id, rules with { Version = 0 }, ct)));
    Assert.Equal(409, stale.Error.Status);
    var floor = await NewFloor();
    var updated = await SaveFloor(floor with { Tables = [floor.Tables[0] with { Label = "West", X = 100, Y = 80 }, floor.Tables[1]] });
    Assert.Equal(floor.Tables[0].TableId, updated.Tables[0].TableId);
    Assert.Equal(floor.Tables[0].ObjectId, updated.Tables[0].ObjectId);
    Assert.NotEqual(floor.PlanRevisionId, updated.PlanRevisionId);
    var thursday = Friday.AddDays(-1);
    await Run(staff, s => s.SaveBookingException(id, thursday, new(thursday, true, null, "Holiday", 0), ct));
    var generate = Generate(floor, thursday, Friday.AddDays(1));
    var preview = await Run(staff, s => s.GenerateNightInventory(id, generate with { Preview = true }, ct));
    Assert.Equal((2, 1, 0), (preview.Created, preview.Skipped, preview.Conflicts));
    await using var db = new CozyDbContext(options);
    Assert.Empty(await db.Set<TableSession>().ToArrayAsync(ct));
    Assert.Empty(await db.Set<InventoryGenerationReceipt>().ToArrayAsync(ct));
    var batch = await Task.WhenAll(Run(staff, s => s.GenerateNightInventory(id, generate, ct)),
      Run(staff, s => s.GenerateNightInventory(id, generate, ct)));
    Assert.All(batch, x => Assert.Equal(preview.Rows, x.Rows));
    var skipped = await Run(staff, s => s.GenerateNightInventory(id, generate with { RequestKey = Guid.NewGuid() }, ct));
    Assert.Equal((0, 3, 0), (skipped.Created, skipped.Skipped, skipped.Conflicts));
    Assert.Equal(2, await db.Set<TableSession>().CountAsync(ct));
    var unpublished = await Run(buyer, s => s.BookingOptions(id, Friday, 4, ct));
    Assert.Equal(BookingDayState.Unpublished, unpublished.State);
    var night = new BookingNight(0, true, floor.PlanRevisionId, [BookingProductKind.Table]);
    await Run(staff, s => s.SaveBookingNight(id, Friday, night, ct));
    var opts = await Run(buyer, s => s.BookingOptions(id, Friday, 4, ct));
    Assert.Equal(BookingDayState.Open, opts.State);
    Assert.Empty(opts.Events);
    Assert.Equal(2, opts.FloorObjects.Length);
    var stage = Assert.Single(opts.FloorObjects, f => f.Kind == "stage");
    Assert.Equal((140, 34, 620, 68), (stage.X, stage.Y, stage.Width, stage.Height));
    var table = Assert.Single(opts.Tables);
    Assert.True(table.Eligible);
    Assert.Equal("T01", table.Code);
    Assert.Equal((600m, 1400m), (table.Money!.PayNow, table.Money.VenueBalance));
    Assert.False(Assert.Single((await Run(buyer, s => s.BookingOptions(id, Friday, 5, ct))).Tables).Eligible);
    var limited = await Run(staff, s => s.Inventory(id, ct, from: Friday, to: Friday));
    var session = Assert.Single(limited);
    var shorter = session.Details with { EndsAt = session.Details.StartsAt.AddMinutes(30) };
    await Run(staff, s => s.SaveInventory(id, session.Id, shorter, ct));
    var duplicate = await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.SaveInventory(id, null,
      session.Details with { StartsAt = shorter.EndsAt.AddMinutes(30), Version = 0 }, ct)));
    Assert.Equal(409, duplicate.Error.Status);
    var first = await Run(buyer, s => s.BookingCalendar(id, thursday, Friday, ct));
    Assert.Equal(new[] { BookingDayState.Closed, BookingDayState.Open }, first.Days.Select(d => d.State));
    Assert.Equal("Holiday", first.Days[0].Reason);
    Assert.Equal(Friday.AddDays(1), first.NextFrom);
    var second = await Run(buyer, s => s.BookingCalendar(id, first.NextFrom, null, ct));
    Assert.Equal(first.NextFrom, second.Days[0].ServiceDate);
    Assert.Empty(await Run(buyer, s => s.AvailableTables(id, ct)));
    clock.Time = PerformanceTime.Instant(Friday.AddDays(1), new(0, 30), PerformanceTime.Bangkok);
    Assert.Equal(Friday, (await Run(buyer, s => s.BookingCalendar(id, null, null, ct))).ServiceToday);
    clock.Time = PerformanceTime.Instant(Friday.AddDays(1), new(4, 0), PerformanceTime.Bangkok);
    Assert.Equal(Friday.AddDays(1), (await Run(buyer, s => s.BookingCalendar(id, null, null, ct))).ServiceToday);
  }

  [Fact]
  public async Task Night_generation_and_legacy_writes_reject_historical_table_aliases_across_all_turns()
  {
    await ConfigureRules();
    var floor = await NewFloor();
    var revised = await SaveFloor(floor with { Tables = [floor.Tables[0] with { Label = "West" }, floor.Tables[1]] });
    var fridayMorning = PerformanceTime.Instant(Friday, new(8, 0), PerformanceTime.Bangkok);
    await Run(staff, s => s.SaveInventory(id, null, new("T01", "Main", 4, 1000, fridayMorning, fridayMorning.AddHours(1), true), ct));
    var generated = await Run(staff, s => s.GenerateNightInventory(id, Generate(revised, Friday, Friday.AddDays(1)), ct));
    Assert.Equal((1, 0, 1), (generated.Created, generated.Skipped, generated.Conflicts));
    Assert.Equal("Conflict", generated.Rows.Single(r => r.ServiceDate == Friday).Outcome);
    var saturdayMorning = fridayMorning.AddDays(1);
    var blocked = await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.SaveInventory(id, null,
      new("T01", "Main", 4, 1000, saturdayMorning, saturdayMorning.AddHours(1), true), ct)));
    Assert.Equal(409, blocked.Error.Status);
  }

  [Fact]
  public async Task Night_catalog_respects_ticket_publication_sale_opening_cutoff_and_monday_purchase_pause()
  {
    await ConfigureRules();
    var gig = Gig.Schedule(id, Friday, new(19, 0), new(1, 0), "Friday", [Guid.NewGuid()]);
    await using var db = new CozyDbContext(options);
    db.Add(gig);
    await db.SaveChangesAsync(ct);
    var opens = clock.Time.AddHours(1);
    await Run(staff, s => s.SaveBookingTier(id, gig.Id.Value, null, new("GA", "Standing", 500, 20, 4, opens, gig.EndsAtUtc), ct));
    await Run(staff, s => s.SaveBookingNight(id, Friday, new(0, true, null, [BookingProductKind.Tickets]), ct));
    var upcoming = await Run(buyer, s => s.BookingOptions(id, Friday, null, ct));
    Assert.Null(upcoming.PlanRevisionId);
    Assert.Equal(BookingDayState.Upcoming, upcoming.State);
    Assert.Equal(opens.ToUnixTimeSeconds(), upcoming.NextSaleAt!.Value.ToUnixTimeSeconds());
    clock.Time = opens;
    Assert.Equal(BookingDayState.Open, (await Run(buyer, s => s.BookingOptions(id, Friday, null, ct))).State);
    clock.Time = clock.Time.AddDays(-1);
    Assert.Equal(BookingDayState.SalesPaused, (await Run(buyer, s => s.BookingOptions(id, Friday, null, ct))).State);
    clock.Time = PerformanceTime.Instant(Friday.AddDays(1), new(1, 30), PerformanceTime.Bangkok);
    Assert.Equal(BookingDayState.Cutoff, (await Run(buyer, s => s.BookingOptions(id, Friday, null, ct))).State);
  }

  [Fact]
  public async Task Night_deal_and_regular_arrivals_compete_for_one_session_and_the_next_night_remains_available()
  {
    await ConfigureRules();
    var floor = await NewFloor();
    var batch = Generate(floor, Friday, Friday.AddDays(1));
    await Run(staff, s => s.GenerateNightInventory(id, batch, ct));
    var start = PerformanceTime.Instant(Friday, new(18, 0), PerformanceTime.Bangkok);
    var end = start.AddHours(8);
    var terms = new PromotionInput("Early table", "Sharing platter", OfferKind.Benefit, 0, "Arrive by 20:30.", "Venue",
      clock.Time.AddHours(-1), end, start, end, 1, 1, Basis: BookingPriceBasis.FixedPackage, BasisAmount: 1600,
      Deposit: 400, EligibleTableIds: [batch.TableDefaults[0].TableId], Inclusions: ["Platter"], MaxPartySize: 4, ArrivalBy: new(20, 30));
    var template = await Run(staff, s => s.SavePromotion(id, null, terms, ct));
    var live = await Run(staff, s => s.Activate(id, new(template.Id, template.Details.Version, 1, end, Guid.NewGuid()), false, ct));
    await Run(staff, s => s.SaveBookingNight(id, Friday, new(0, true, floor.PlanRevisionId, [BookingProductKind.Deal, BookingProductKind.Table]), ct));
    await Run(staff, s => s.SaveBookingNight(id, Friday.AddDays(1), new(0, true, floor.PlanRevisionId, [BookingProductKind.Table]), ct));
    var options = await Run(buyer, s => s.BookingOptions(id, Friday, 4, ct));
    var table = Assert.Single(options.Tables);
    var deal = Assert.Single(Assert.Single(options.Deals).Sessions);
    Assert.Equal(start.AddHours(2.5), deal.ArrivalInstants.Last());
    Assert.Equal((400m, 1200m), (deal.Money.PayNow, deal.Money.VenueBalance));
    Assert.Empty(await Run(buyer, s => s.ForVenuesAsync([id], ct)));
    var regular = new HoldInput(id, null, null, Guid.NewGuid(), ServiceDate: Friday, ProductKind: BookingProductKind.Table,
      SessionId: table.SessionId, PartySize: 4, ArrivalAt: start.AddHours(1), SelectionVersion: table.SelectionVersion);
    var promo = regular with
    {
      RequestKey = Guid.NewGuid(),
      ProductKind = BookingProductKind.Deal,
      DealId = live.Id,
      ArrivalAt = deal.ArrivalInstants.Last(),
      SelectionVersion = deal.SelectionVersion
    };
    async Task<BookingItem?> TryHold(Guid user, HoldInput input)
    {
      try
      {
        return await Run(user, s => s.Hold(input, ct));
      }
      catch (CommerceException e) when (e.Error.Status == 409)
      {
        return null;
      }
    }
    var held = await Task.WhenAll(TryHold(buyer, regular), TryHold(other, promo));
    var winner = Assert.Single(held.OfType<BookingItem>());
    Assert.Equal(BookingDayState.SoldOut, (await Run(buyer, s => s.BookingOptions(id, Friday, 4, ct))).State);
    Assert.Equal(BookingDayState.Open, (await Run(buyer, s => s.BookingOptions(id, Friday.AddDays(1), 4, ct))).State);
    var owner = held[0] == null ? other : buyer;
    var selection = held[0] == null ? promo : regular;
    Assert.Equal(winner.Id, (await Run(owner, s => s.Hold(selection, ct))).Id);
    await Run(owner, s => s.ReleaseHold(winner.Id, ct));
    Assert.Equal(BookingDayState.Open, (await Run(buyer, s => s.BookingOptions(id, Friday, 4, ct))).State);
  }
}
