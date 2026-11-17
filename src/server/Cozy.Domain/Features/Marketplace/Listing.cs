namespace Cozy.Domain.Features.Marketplace;

using Cozy.Domain.Common;

public readonly record struct ListingId(Guid Value);

public enum ListingStatus
{
  Active = 0,
  Reserved = 1,
  Paid = 2,
  Completed = 3,
  Cancelled = 4,
  Disputed = 5
}

/// <summary>
/// Face-value resale. The price cap is a domain invariant, not a UI rule: a listing above the
/// ticket face value cannot be constructed.
/// </summary>
public sealed class Listing : AggregateRoot<ListingId>
{
  private Listing() : base(default) { }

  private Listing(ListingId id, Guid ticketId, Guid sellerUserId, decimal faceValue, decimal askingPrice) : base(id)
  {
    TicketId = ticketId;
    SellerUserId = sellerUserId;
    FaceValue = faceValue;
    AskingPrice = askingPrice;
  }

  public Guid TicketId { get; private set; }

  public Guid SellerUserId { get; private set; }

  public Guid? BuyerUserId { get; private set; }

  public decimal FaceValue { get; private set; }

  public decimal AskingPrice { get; private set; }

  public ListingStatus Status { get; private set; } = ListingStatus.Active;

  public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

  public DateTimeOffset? ReservedUntil { get; private set; }

  public static Listing Create(Guid ticketId, Guid sellerUserId, decimal faceValue, decimal askingPrice)
  {
    if (askingPrice > faceValue)
    {
      throw new DomainException("listing_price_above_face_value", "resale price cannot exceed the ticket face value");
    }

    return new Listing(
      new ListingId(Guid.NewGuid()),
      Guard.NotEmpty(ticketId, nameof(ticketId)),
      Guard.NotEmpty(sellerUserId, nameof(sellerUserId)),
      Guard.NotNegative(faceValue, nameof(faceValue)),
      Guard.Positive(askingPrice, nameof(askingPrice)));
  }

  public void Reserve(Guid buyerUserId, DateTimeOffset now)
  {
    if (Status != ListingStatus.Active)
    {
      throw new DomainException("listing_not_available", "this listing is no longer available");
    }

    if (buyerUserId == SellerUserId)
    {
      throw new DomainException("listing_self_purchase", "you cannot buy your own listing");
    }

    BuyerUserId = Guard.NotEmpty(buyerUserId, nameof(buyerUserId));
    Status = ListingStatus.Reserved;
    ReservedUntil = now.AddMinutes(30);
  }

  public void MarkPaid()
  {
    if (Status != ListingStatus.Reserved)
    {
      throw new DomainException("listing_not_reserved", "only a reserved listing can be paid");
    }

    Status = ListingStatus.Paid;
  }

  public void Complete() => Status = ListingStatus.Completed;

  public void Dispute()
  {
    if (Status is ListingStatus.Completed or ListingStatus.Cancelled)
    {
      throw new DomainException("listing_not_disputable", $"a {Status} listing cannot be disputed");
    }

    Status = ListingStatus.Disputed;
  }

  public void Cancel()
  {
    if (Status is ListingStatus.Paid or ListingStatus.Completed)
    {
      throw new DomainException("listing_not_cancellable", "a paid listing cannot be cancelled");
    }

    Status = ListingStatus.Cancelled;
  }
}
