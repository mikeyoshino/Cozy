namespace Cozy.Mobile.Core.Bookings;

using Cozy.Contracts.Features.Promotions;

public sealed class ReservationDraft(Guid venueId, Guid? dealId, Guid? tableId, Guid? ticketTypeId)
{
  private readonly Dictionary<int, Guid> _attempts = [];

  public int Quantity { get; set; } = 1;
  public int Available { get; set; }
  public bool CanReserve => Quantity is >= 1 and <= 100 && Quantity <= Available && (tableId is null || Quantity == 1);
  public bool HasPendingAttempt => _attempts.ContainsKey(Quantity);

  public HoldInput GetRequest()
  {
    if (!_attempts.TryGetValue(Quantity, out var key))
    {
      if (!CanReserve)
      {
        throw new InvalidOperationException("The requested quantity is unavailable.");
      }
      _attempts[Quantity] = key = Guid.NewGuid();
    }
    return new(venueId, dealId, tableId, key, Quantity, ticketTypeId);
  }

  public void Complete(HoldInput request) => _attempts.Remove(request.Quantity);

  public void Restore(HoldInput request) => _attempts[request.Quantity] = request.RequestKey;
}
