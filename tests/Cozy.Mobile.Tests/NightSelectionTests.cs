namespace Cozy.Mobile.Tests;

using Cozy.Contracts.Features.Bookings;
using Cozy.Mobile.Core.Bookings;
using Xunit;

public sealed class NightSelectionTests
{
  private readonly Guid _venue = Guid.NewGuid();
  private readonly DateOnly _night = new(2026, 11, 24);
  private readonly DateTimeOffset _arrival = new(2026, 11, 24, 20, 30, 0, TimeSpan.FromHours(7));

  [Fact]
  public void Deal_uses_its_own_money_version_and_arrivals_and_rejects_a_stale_night()
  {
    var table = new BookingTableOption(Guid.NewGuid(), Guid.NewGuid(), "T01", "Main", 4, true, null,
      [_arrival], new("THB", BookingPriceBasis.MinimumSpend, 2000, 600, 0, 600, 1400), "regular");
    var eligible = new BookingDealSession(table.SessionId!.Value, [_arrival],
      new("THB", BookingPriceBasis.MinimumSpend, 1600, 400, 0, 400, 1200), "early");
    var deal = new BookingDealOption(Guid.NewGuid(), "Early Night", "", _arrival.AddDays(-1), _arrival,
      _arrival, _arrival.AddHours(2), 4, [], 4, [eligible]);
    var options = Options() with { Tables = [table], Deals = [deal] };
    var draft = new NightSelection(_venue);
    draft.SelectDate(_night);
    draft.Apply(options);
    draft.SelectKind(BookingProductKind.Deal);
    draft.SelectDeal(deal.DealId);
    draft.SelectTable(table.TableId);
    Assert.Equal(400, draft.Money!.PayNow);
    Assert.Equal(1200, draft.Money.VenueBalance);
    Assert.Equal("early", draft.CreateRequest().SelectionVersion);
    Assert.False(draft.ChangeParty(3));
    Assert.True(draft.CanReview);
    Assert.Equal(3, draft.CreateRequest().PartySize);
    Assert.Equal(_arrival, draft.Arrival);
    Assert.True(draft.ChangeParty(5));
    Assert.False(draft.CanReview);
    Assert.Null(draft.Table);
    Assert.Empty(draft.Options!.Deals.Single().Sessions);
    Assert.False(draft.ChangeParty(2));
    Assert.Single(draft.Options.Deals.Single().Sessions);
    Assert.Null(draft.Table);
    draft.SelectDate(_night.AddDays(1));
    draft.Apply(options);
    Assert.Null(draft.Table);
    Assert.False(draft.CanReview);
  }

  [Fact]
  public void Ticket_quantities_share_one_event_and_refresh_removes_invalid_stock()
  {
    var general = new BookingTicketTier(Guid.NewGuid(), "General", "", 3, 2, 500, "a", true, null);
    var front = new BookingTicketTier(Guid.NewGuid(), "Front", "", 2, 1, 750, "b", true, null);
    var gig = new BookingEventOption(Guid.NewGuid(), "Live", _arrival, _arrival.AddHours(1), [general, front]);
    var options = Options() with { Events = [gig] };
    var draft = new NightSelection(_venue);
    draft.SelectDate(_night);
    draft.Apply(options);
    draft.SelectKind(BookingProductKind.Tickets);
    draft.SetQuantity(general.TicketTypeId, 2);
    draft.SetQuantity(front.TicketTypeId, 1);
    Assert.Equal(1750, draft.Money!.PayNow);
    Assert.Equal(2, draft.CreateRequest().TicketLines!.Count);
    Assert.True(draft.Apply(options with { Events = [gig with { Tiers = [general with { CapacityRemaining = 1 }, front] }] }));
    Assert.Equal(750, draft.Money!.PayNow);
    draft.SelectKind(BookingProductKind.Table);
    Assert.False(draft.CanReview);
  }

  private BookingOptions Options() => new(_venue, _night, "Asia/Bangkok", BookingDayState.Open,
    null, null, Guid.NewGuid(), [], [], [], [], 3, "Policy", 6, 10);

  [Fact]
  public void Deal_only_night_uses_the_deal_session_and_respects_the_venues_smaller_party_limit()
  {
    var draft = new NightSelection(_venue);
    var session = Guid.NewGuid();
    var table = new BookingTableOption(Guid.NewGuid(), session, "T01", "Main", 2, false,
      "ProductDisabled", [], null, null);
    var deal = new BookingDealOption(Guid.NewGuid(), "Pair", "", _arrival.AddDays(-1), _arrival, _arrival,
      _arrival.AddHours(1), 1, [], 2, [new(session, [_arrival], new("THB", BookingPriceBasis.FixedPackage,
        1000, 200, 0, 200, 800), "offer")]);
    draft.SelectDate(_night);
    draft.Apply(Options() with { PartyLimit = 2, Tables = [table], Deals = [deal] });
    Assert.Equal(2, draft.Party);
    Assert.False(draft.CanSelect(table));
    draft.SelectKind(BookingProductKind.Deal);
    draft.SelectDeal(deal.DealId);
    draft.SelectTable(table.TableId);
    Assert.Equal(200, draft.Money!.PayNow);
    Assert.Equal(session, draft.CreateRequest().SessionId);
  }
}
