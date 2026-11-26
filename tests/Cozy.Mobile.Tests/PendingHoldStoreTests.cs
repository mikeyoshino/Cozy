namespace Cozy.Mobile.Tests;

using Cozy.Contracts.Features.Promotions;
using Cozy.Mobile.Core.Bookings;
using Xunit;

public sealed class PendingHoldStoreTests
{
  [Fact]
  public void Mixed_ticket_intent_reuses_durable_key_across_process_and_tier_order()
  {
    var directory = Directory.CreateTempSubdirectory();
    try
    {
      var owner = Guid.NewGuid();
      var first = new BookingTicketLineInput(Guid.NewGuid(), 2, "a");
      var second = new BookingTicketLineInput(Guid.NewGuid(), 1, "b");
      var request = new HoldInput(Guid.NewGuid(), null, null, Guid.NewGuid(), ServiceDate: new(2026, 11, 27),
        ProductKind: Contracts.Features.Bookings.BookingProductKind.Tickets, GigId: Guid.NewGuid(), TicketLines: [first, second]);
      new PendingHoldStore(directory.FullName).Remember(owner, request, "Friday");
      var recovered = new PendingHoldStore(directory.FullName).Remember(owner,
        request with { RequestKey = Guid.NewGuid(), TicketLines = [second, first] }, "Friday");
      Assert.Equal(request.RequestKey, recovered.Request.RequestKey);
      Assert.Single(new PendingHoldStore(directory.FullName).Read(owner, request.VenueId));
    }
    finally { directory.Delete(recursive: true); }
  }

  [Fact]
  public void New_process_recovers_the_exact_hold_for_this_customer_and_product_until_acknowledged()
  {
    var directory = Directory.CreateTempSubdirectory();
    try
    {
      var customer = Guid.NewGuid();
      var venue = Guid.NewGuid();
      var ticket = Guid.NewGuid();
      var request = new HoldInput(venue, null, null, Guid.NewGuid(), 3, ticket);
      var original = new PendingHoldStore(directory.FullName).Remember(customer, request, "Balcony");
      var restarted = new PendingHoldStore(directory.FullName);
      Assert.Empty(restarted.Read(Guid.NewGuid(), venue));
      Assert.Empty(restarted.Read(customer, Guid.NewGuid()));
      Assert.Equal(original, Assert.Single(restarted.Read(customer, venue)));
      var draft = new ReservationDraft(venue, null, null, ticket) { Quantity = 3, Available = 0 };
      draft.Restore(original.Request);
      Assert.False(draft.CanReserve);
      Assert.Equal(request, draft.GetRequest());
      Assert.Equal(original, restarted.Remember(customer, request with { RequestKey = Guid.NewGuid() }, "Balcony"));

      var second = restarted.Remember(customer, request with { RequestKey = Guid.NewGuid(), Quantity = 1 }, "Balcony");
      restarted.Complete(customer, request);
      Assert.Equal(second, Assert.Single(new PendingHoldStore(directory.FullName).Read(customer, venue)));
      restarted.Complete(customer, second.Request);
      Assert.Empty(restarted.Read(customer, venue));
    }
    finally
    {
      directory.Delete(recursive: true);
    }
  }
}
