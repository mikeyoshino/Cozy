namespace Cozy.Api.UnitTests.Features.Promotions;

using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

public sealed partial class BookingConcurrencyTests
{
  [Fact]
  public async Task Group_code_and_roster_share_one_admission_for_the_confirmed_night()
  {
    var rules = await ConfigureRules();
    var floor = await NewFloor();
    await Run(staff, s => s.GenerateNightInventory(id, Generate(floor, Friday, Friday), ct));
    await Run(staff, s => s.SaveBookingNight(id, Friday, new(0, true, floor.PlanRevisionId, [BookingProductKind.Table]), ct));
    var choices = await Run(buyer, s => s.BookingOptions(id, Friday, 2, ct));
    var table = Assert.Single(choices.Tables);
    var arrival = table.ArrivalInstants.First();
    var hold = await Run(buyer, s => s.Hold(new(id, null, null, Guid.NewGuid(), ServiceDate: Friday,
      ProductKind: BookingProductKind.Table, SessionId: table.SessionId, PartySize: 2, ArrivalAt: arrival,
      SelectionVersion: table.SelectionVersion), ct));
    var paid = await Run(buyer, s => s.Checkout(hold.Id, new("Friday guest", rules.PolicyVersion, true), ct), SimulatedPayments);
    var code = new BenefitCode(paid.BenefitCode!, Friday);
    var record = new RecordBookingArrival(Friday, Guid.NewGuid());
    clock.Time = arrival;
    await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.FindBenefit(id, code with { ServiceDate = Friday.AddDays(1) }, true, ct)));
    Assert.Null((await Run(staff, s => s.FindBenefit(id, code, false, ct))).RedeemedAt);
    var admission = Run(staff, s => s.RecordArrival(id, hold.Id, record, ct));
    var redemption = Run(staff, s => s.FindBenefit(id, code, true, ct));
    await Task.WhenAll(admission, redemption);
    Assert.Equal((await admission).ArrivedAt, (await redemption).RedeemedAt);
    Assert.NotEqual((await admission).AlreadyRecorded, (await redemption).AlreadyRedeemed);
    Assert.True((await Run(staff, s => s.RecordArrival(id, hold.Id, record, ct))).AlreadyRecorded);
    var occupied = await Run(buyer, s => s.BookingOptions(id, Friday, 2, ct));
    Assert.False(Assert.Single(occupied.Tables).Eligible);
  }

  [Fact]
  public async Task Roster_scan_and_resolution_are_scoped_to_authorized_staff_and_idempotent()
  {
    var (intent, rules) = await TicketNight();
    var held = await Run(buyer, s => s.Hold(intent, ct));
    var date = intent.ServiceDate!.Value;
    var consent = new BookingCheckoutInput("Friday guest", rules.PolicyVersion, true);
    var paid = await Run(buyer, s => s.Checkout(held.Id, consent, ct), SimulatedPayments);
    Assert.Equal(BookingState.Confirmed, paid.State);
    await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, s => s.Roster(id, date, null, null, 1, null, ct)));
    var roster = await Run(staff, s => s.Roster(id, date, BookingState.Confirmed, "guest", 1, null, ct));
    var row = Assert.Single(roster.Items);
    Assert.Equal(paid.Id, row.Id);
    var details = await Run(staff, s => s.StaffBooking(id, row.Id, ct));
    Assert.Equal(2, details.Lines.Length);
    var scan = new ScanNightTicket(paid.TicketCodes!.First(), date, Guid.NewGuid());
    await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.ScanTicket(id, scan, ct)));
    await using var db = new CozyDbContext(options);
    var gig = await db.Gigs.AsNoTracking().SingleAsync(ct);
    clock.Time = gig.StartsAtUtc.AddMinutes(1);
    await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.ScanTicket(Guid.NewGuid(), scan, ct)));
    await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.ScanTicket(id, scan with { ServiceDate = date.AddDays(1) }, ct)));
    var scans = await Task.WhenAll(Run(staff, s => s.ScanTicket(id, scan, ct)), Run(staff, s => s.ScanTicket(id, scan, ct)));
    Assert.Single(scans, x => x.AlreadyRecorded);
    Assert.Equal(scans[0].ArrivedAt, scans[1].ArrivedAt);
    await Assert.ThrowsAsync<CommerceException>(() => Run(staff, s => s.ScanTicket(id, scan with { Code = paid.TicketCodes![1] }, ct)));

    await Run(buyer, async s =>
    {
      await s.ApplyPayment(new("case-event", "extra-capture", paid.Id, id.ToString("N"), paid.Price + 1, "THB", true), ct);
      return true;
    });
    await Assert.ThrowsAsync<CommerceException>(() => Run(buyer, s => s.PaymentCases(id, "all", null, 40, ct)));
    var item = Assert.Single((await Run(staff, s => s.PaymentCases(id, "open", null, 40, ct))).Items);
    Assert.Equal("AmountMismatch", item.Reason);
    var resolution = new ResolvePaymentCase(item.Version, Guid.NewGuid(), "RefundVerified", "refund-proof", "");
    var resolved = await Run(staff, s => s.ResolveCase(id, item.Id, resolution, ct));
    Assert.Equal(1, resolved.Version);
    Assert.Equal(resolved, await Run(staff, s => s.ResolveCase(id, item.Id, resolution, ct)));
    Assert.Empty((await Run(staff, s => s.PaymentCases(id, "open", null, 40, ct))).Items);
    Assert.Equal(resolved, Assert.Single((await Run(staff, s => s.PaymentCases(id, "resolved", null, 40, ct))).Items));
    Assert.Equal(BookingState.Confirmed, (await Run(buyer, s => s.MyBooking(paid.Id, ct))).State);
  }
}
