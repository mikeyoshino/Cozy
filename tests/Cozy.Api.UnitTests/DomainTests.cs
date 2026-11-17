namespace Cozy.Server.UnitTests;

using Cozy.Domain.Features.Gigs;
using Cozy.Domain.Features.Marketplace;
using Cozy.Domain.Features.Ticketing;
using Cozy.Domain.Common;
using Xunit;

public sealed class TicketingDomainTests
{
  [Fact]
  public void Ticket_type_cannot_be_oversold()
  {
    var ticketType = TicketType.Create(Guid.NewGuid(), "General Admission", 450m, capacity: 2);

    ticketType.Reserve(2);

    Assert.Equal(0, ticketType.Remaining);
    Assert.Throws<DomainException>(() => ticketType.Reserve(1));
  }

  [Fact]
  public void Ticket_cannot_be_checked_in_twice()
  {
    var ticket = Ticket.Issue(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 450m);

    ticket.CheckIn(DateTimeOffset.UtcNow);

    Assert.Equal(TicketStatus.CheckedIn, ticket.Status);
    Assert.Throws<DomainException>(() => ticket.CheckIn(DateTimeOffset.UtcNow));
  }
}

public sealed class MarketplaceDomainTests
{
  [Fact]
  public void Listing_cannot_exceed_the_face_value()
  {
    var exception = Assert.Throws<DomainException>(
      () => Listing.Create(Guid.NewGuid(), Guid.NewGuid(), faceValue: 500m, askingPrice: 600m));

    Assert.Equal("listing_price_above_face_value", exception.Code);
  }

  [Fact]
  public void Listing_can_be_reserved_once()
  {
    var listing = Listing.Create(Guid.NewGuid(), Guid.NewGuid(), faceValue: 500m, askingPrice: 500m);
    var buyer = Guid.NewGuid();

    listing.Reserve(buyer, DateTimeOffset.UtcNow);

    Assert.Equal(ListingStatus.Reserved, listing.Status);
    Assert.Throws<DomainException>(() => listing.Reserve(buyer, DateTimeOffset.UtcNow));
  }

  [Fact]
  public void Seller_cannot_buy_their_own_listing()
  {
    var seller = Guid.NewGuid();
    var listing = Listing.Create(Guid.NewGuid(), seller, faceValue: 500m, askingPrice: 400m);

    Assert.Throws<DomainException>(() => listing.Reserve(seller, DateTimeOffset.UtcNow));
  }
}

public sealed class GigsDomainTests
{
  [Fact]
  public void Gig_cannot_start_and_end_at_the_same_time()
  {
    Assert.Throws<DomainException>(
      () => Gig.Schedule(
        Guid.NewGuid(),
        DateOnly.FromDateTime(DateTime.UtcNow),
        new TimeOnly(23, 0),
        new TimeOnly(23, 0),
        "Indie Night",
        [Guid.NewGuid()]));
  }

  [Fact]
  public void Gig_may_run_past_midnight()
  {
    var gig = Gig.Schedule(
      Guid.NewGuid(),
      DateOnly.FromDateTime(DateTime.UtcNow),
      new TimeOnly(22, 0),
      new TimeOnly(1, 0),
      "Late EDM",
      [Guid.NewGuid()]);

    Assert.True(gig.EndsNextDay);
  }

  [Fact]
  public void Gig_requires_a_lineup()
  {
    Assert.Throws<DomainException>(
      () => Gig.Schedule(
        Guid.NewGuid(),
        DateOnly.FromDateTime(DateTime.UtcNow),
        new TimeOnly(21, 0),
        new TimeOnly(23, 0),
        "Indie Night",
        []));
  }
}
