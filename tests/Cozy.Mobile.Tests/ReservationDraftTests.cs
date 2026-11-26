namespace Cozy.Mobile.Tests;

using Cozy.Mobile.Core.Bookings;
using Xunit;

public sealed class ReservationDraftTests
{
  [Fact]
  public void Stock_changes_preserve_quantity_and_ambiguous_retries_keep_the_original_key()
  {
    var ticket = Guid.NewGuid();
    var draft = new ReservationDraft(Guid.NewGuid(), null, null, ticket) { Quantity = 3, Available = 4 };
    var request = draft.GetRequest();
    Assert.Equal(ticket, request.TicketTypeId);
    draft.Available = 1;
    Assert.False(draft.CanReserve);
    Assert.Equal(3, draft.Quantity);
    Assert.Equal(request, draft.GetRequest());

    draft.Quantity = 1;
    Assert.True(draft.CanReserve);
    var differentOrder = draft.GetRequest();
    Assert.NotEqual(request.RequestKey, differentOrder.RequestKey);
    draft.Complete(differentOrder);
    Assert.False(draft.HasPendingAttempt);
    draft.Quantity = 3;
    Assert.True(draft.HasPendingAttempt);
    Assert.Equal(request, draft.GetRequest());
  }
}
