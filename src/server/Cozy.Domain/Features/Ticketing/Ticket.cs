namespace Cozy.Domain.Features.Ticketing;

using Cozy.Domain.Common;

public readonly record struct TicketTypeId(Guid Value);

public readonly record struct TicketOrderId(Guid Value);

public readonly record struct TicketId(Guid Value);

public enum TicketOrderStatus
{
  Pending = 0,
  Paid = 1,
  Issued = 2,
  Cancelled = 3
}

public enum TicketStatus
{
  Issued = 0,
  CheckedIn = 1,
  Listed = 2,
  Transferred = 3,
  Void = 4
}

/// <summary>A sellable allocation for one gig. Holds the face value and the remaining quota.</summary>
public sealed class TicketType : AggregateRoot<TicketTypeId>
{
  private TicketType() : base(default) => Name = null!;

  private TicketType(TicketTypeId id, Guid gigId, string name, decimal price, int capacity) : base(id)
  {
    GigId = gigId;
    Name = name;
    Price = price;
    Capacity = capacity;
  }

  public Guid GigId { get; private set; }

  public string Name { get; private set; }

  public decimal Price { get; private set; }

  public int Capacity { get; private set; }

  public int Sold { get; private set; }

  public string? Zone { get; private set; }
  public int? MaxPerBooking { get; private set; }
  public DateTimeOffset? SaleFrom { get; private set; }
  public DateTimeOffset? SaleUntil { get; private set; }
  public int BookingVersion { get; private set; }

  public void ConfigureBooking(string name, string zone, decimal price, int capacity, int maxPerBooking,
    DateTimeOffset saleFrom, DateTimeOffset saleUntil)
  {
    if (capacity < Sold || capacity <= 0 || maxPerBooking <= 0 || maxPerBooking > capacity ||
        price < 0 || price > 100000 || saleFrom >= saleUntil)
    {
      throw new DomainException("ticket_configuration_invalid", "Invalid ticket pricing, capacity or sales window.");
    }
    Name = Guard.NotEmpty(name, nameof(name)).Trim();
    Zone = Guard.NotEmpty(zone, nameof(zone)).Trim();
    Price = price;
    Capacity = capacity;
    MaxPerBooking = maxPerBooking;
    SaleFrom = saleFrom.ToUniversalTime();
    SaleUntil = saleUntil.ToUniversalTime();
    BookingVersion++;
  }

  public int Remaining => Capacity - Sold;

  public static bool SalesOpenAt(DateTimeOffset instant) => instant.UtcDateTime.DayOfWeek != DayOfWeek.Monday;

  public static TicketType CreateBookingTier(Guid gigId, string name, string zone, decimal price, int capacity,
    int maxPerBooking, DateTimeOffset saleFrom, DateTimeOffset saleUntil)
  {
    var tier = new TicketType(new TicketTypeId(Guid.NewGuid()), Guard.NotEmpty(gigId, nameof(gigId)), name, price, capacity);
    tier.ConfigureBooking(name, zone, price, capacity, maxPerBooking, saleFrom, saleUntil);
    return tier;
  }

  public static TicketType Create(Guid gigId, string name, decimal price, int capacity)
  {
    var ticketType = new TicketType(
      new TicketTypeId(Guid.NewGuid()),
      Guard.NotEmpty(gigId, nameof(gigId)),
      Guard.NotEmpty(name, nameof(name)).Trim(),
      Guard.Positive(price, nameof(price)),
      Guard.Positive(capacity, nameof(capacity)));

    if (ticketType.Price > 100_000m)
    {
      throw new DomainException("ticket_price_too_high", "ticket price exceeds the allowed maximum");
    }

    return ticketType;
  }

  public void Reserve(int quantity)
  {
    Guard.Positive(quantity, nameof(quantity));

    if (quantity > Remaining)
    {
      throw new DomainException("ticket_sold_out", $"only {Remaining} ticket(s) left");
    }

    Sold += quantity;
  }

  public void Release(int quantity)
  {
    Guard.Positive(quantity, nameof(quantity));

    if (quantity > Sold)
    {
      throw new InvalidOperationException("Cannot release more tickets than were reserved.");
    }

    Sold -= quantity;
  }
}

/// <summary>A purchase. Payment is confirmed by a payment provider before status becomes Paid.</summary>
public sealed class TicketOrder : AggregateRoot<TicketOrderId>
{
  private TicketOrder() : base(default) { }

  private TicketOrder(TicketOrderId id, Guid ticketTypeId, Guid buyerUserId, int quantity, decimal unitPrice) : base(id)
  {
    TicketTypeId = ticketTypeId;
    BuyerUserId = buyerUserId;
    Quantity = quantity;
    UnitPrice = unitPrice;
  }

  public Guid TicketTypeId { get; private set; }

  public Guid BuyerUserId { get; private set; }

  public Guid? RequestKey { get; private set; }

  public int Quantity { get; private set; }

  public decimal UnitPrice { get; private set; }

  public decimal Total => UnitPrice * Quantity;

  public TicketOrderStatus Status { get; private set; } = TicketOrderStatus.Pending;

  public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

  public static TicketOrder Create(Guid ticketTypeId, Guid buyerUserId, int quantity, decimal unitPrice, TicketOrderId? orderId = null,
    Guid? requestKey = null)
    => new(
      orderId ?? new TicketOrderId(Guid.NewGuid()),
      Guard.NotEmpty(ticketTypeId, nameof(ticketTypeId)),
      Guard.NotEmpty(buyerUserId, nameof(buyerUserId)),
      Guard.Positive(quantity, nameof(quantity)),
      Guard.Positive(unitPrice, nameof(unitPrice))) { RequestKey = requestKey };

  public static TicketOrder FromPromotion(Guid ticketTypeId, Guid buyerUserId, int quantity, decimal unitPrice, TicketOrderId? orderId = null,
    Guid? requestKey = null)
  {
    if (unitPrice < 0)
    {
      throw new ArgumentOutOfRangeException(nameof(unitPrice));
    }

    return new(orderId ?? new TicketOrderId(Guid.NewGuid()), Guard.NotEmpty(ticketTypeId, nameof(ticketTypeId)),
      Guard.NotEmpty(buyerUserId, nameof(buyerUserId)), Guard.Positive(quantity, nameof(quantity)), unitPrice) { RequestKey = requestKey };
  }

  public void MarkPaid()
  {
    if (Status != TicketOrderStatus.Pending)
    {
      throw new DomainException("ticket_order_invalid_state", $"cannot pay an order in state {Status}");
    }

    Status = TicketOrderStatus.Paid;
  }

  public void MarkIssued() => Status = TicketOrderStatus.Issued;

  public void Cancel()
  {
    if (Status is TicketOrderStatus.Paid or TicketOrderStatus.Issued)
    {
      throw new DomainException("ticket_order_invalid_state", "a paid order must be refunded, not cancelled");
    }

    Status = TicketOrderStatus.Cancelled;
  }
}

/// <summary>One admission pass. Code is rotated per check-in window; ownership can move via the marketplace.</summary>
public sealed class Ticket : AggregateRoot<TicketId>
{
  private Ticket() : base(default) { Code = null!; }

  private Ticket(TicketId id, Guid ticketOrderId, Guid ticketTypeId, Guid ownerUserId, string code, decimal faceValue) : base(id)
  {
    TicketOrderId = ticketOrderId;
    TicketTypeId = ticketTypeId;
    OwnerUserId = ownerUserId;
    Code = code;
    FaceValue = faceValue;
  }

  public Guid TicketOrderId { get; private set; }

  public Guid TicketTypeId { get; private set; }

  public Guid OwnerUserId { get; private set; }

  public string Code { get; private set; }

  public decimal FaceValue { get; private set; }

  public TicketStatus Status { get; private set; } = TicketStatus.Issued;

  public DateTimeOffset? CheckedInAt { get; private set; }

  public static Ticket Issue(Guid ticketOrderId, Guid ticketTypeId, Guid ownerUserId, decimal faceValue)
    => new(
      new TicketId(Guid.NewGuid()),
      Guard.NotEmpty(ticketOrderId, nameof(ticketOrderId)),
      Guard.NotEmpty(ticketTypeId, nameof(ticketTypeId)),
      Guard.NotEmpty(ownerUserId, nameof(ownerUserId)),
      Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
      faceValue);

  public void CheckIn(DateTimeOffset at)
  {
    if (Status != TicketStatus.Issued)
    {
      throw new DomainException("ticket_not_admissible", $"ticket cannot be used while {Status}");
    }

    Status = TicketStatus.CheckedIn;
    CheckedInAt = at;
  }

  public void List()
  {
    if (Status != TicketStatus.Issued)
    {
      throw new DomainException("ticket_not_listable", "only an unused ticket can be listed");
    }

    Status = TicketStatus.Listed;
  }

  public void TransferTo(Guid buyerUserId)
  {
    if (Status != TicketStatus.Listed)
    {
      throw new DomainException("ticket_not_transferable", "ticket is not listed for resale");
    }

    OwnerUserId = Guard.NotEmpty(buyerUserId, nameof(buyerUserId));
    Status = TicketStatus.Issued;
  }

  public void CancelListing()
  {
    if (Status == TicketStatus.Listed)
    {
      Status = TicketStatus.Issued;
    }
  }
}
