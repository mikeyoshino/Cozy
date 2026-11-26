namespace Cozy.Domain.Features.Promotions;

public static class OfferPricing
{
  public static decimal UnitPrice(decimal original, string kind, decimal value)
  {
    decimal discounted = kind switch
    {
      "Amount" => original - value,
      "Percent" => original * (100m - value) / 100m,
      "Benefit" => original,
      _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
    return Math.Max(0, decimal.Round(discounted, 2, MidpointRounding.AwayFromZero));
  }
}

public sealed class TableSession
{
  public DateOnly? ServiceDate { get; set; }
  public Guid? PhysicalTableId { get; set; }
  public Guid? PlanRevisionId { get; set; }
  public string? Basis { get; set; }
  public decimal? Deposit { get; set; }
  public TimeOnly[]? AllowedArrivals { get; set; }
  public DateTimeOffset? SaleFrom { get; set; }
  public DateTimeOffset? SaleUntil { get; set; }
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid VenueId { get; set; }
  public string TableCode { get; set; } = "";
  public string Zone { get; set; } = "";
  public decimal Price { get; set; }
  public int Capacity { get; set; }
  public bool OnSale { get; set; }
  public DateTimeOffset StartsAt { get; set; }
  public DateTimeOffset EndsAt { get; set; }
  public Guid? GigId { get; set; }
  public int Version { get; set; }
}

public sealed class ApprovedCampaign
{
  public Guid Id { get; set; }
  public Guid VenueId { get; set; }
  public string Name { get; set; } = "";
  public DateTimeOffset ApprovedUntil { get; set; }
}

public sealed class PromotionTemplate
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid VenueId { get; set; }
  public string TermsJson { get; set; } = "";
  public int Version { get; set; }
}

public sealed class LiveOffer
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid VenueId { get; set; }
  public Guid PromotionId { get; set; }
  public string TermsJson { get; set; } = "";
  public bool IsFlash { get; set; }
  public bool Paused { get; set; }
  public bool Ended { get; set; }
  public int? Quota { get; set; }
  public DateTimeOffset EndsAt { get; set; }
  public int Version { get; set; } = 1;
}

public sealed class CommerceReceipt
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid VenueId { get; set; }
  public Guid ActorId { get; set; }
  public Guid RequestKey { get; set; }
  public string Payload { get; set; } = "";
  public Guid OfferId { get; set; }
}

public enum ReservationStatus { Held, Confirmed, Expired, Failed, Reconciliation, Released }

public sealed class PromotionReservation
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid VenueId { get; set; }
  public Guid UserId { get; set; }
  public Guid RequestKey { get; set; }
  public Guid? DealId { get; set; }
  public Guid? GigId { get; set; }
  public Guid? InventoryId { get; set; }
  public Guid? TicketTypeId { get; set; }
  public int Quantity { get; set; }
  public decimal OriginalPrice { get; set; }
  public decimal Price { get; set; }
  public string Name { get; set; } = "";
  public string? TableCode { get; set; }
  public string Terms { get; set; } = "";
  public string Sponsor { get; set; } = "";
  public DateTimeOffset UseFrom { get; set; }
  public DateTimeOffset UseUntil { get; set; }
  public DateTimeOffset ExpiresAt { get; set; }
  public DateTimeOffset CreatedAt { get; set; }
  public DateTimeOffset? ConfirmedAt { get; set; }
  public ReservationStatus Status { get; set; }
  public string? CheckoutUrl { get; set; }
  public string? PaymentMethod { get; set; }
  public string? PaymentEmail { get; set; }
  public string? PaymentQrData { get; set; }
  public string? ProviderIntentId { get; set; }
  public string? Reference { get; set; }
  public DateOnly? ServiceDate { get; set; }
  public string? TimeZoneId { get; set; }
  public string? VenueName { get; set; }
  public string? ProductKind { get; set; }
  public int? PartySize { get; set; }
  public DateTimeOffset? ArrivalAt { get; set; }
  public DateTimeOffset? FirstPerformanceAt { get; set; }
  public string? BookingName { get; set; }
  public int? PolicyVersion { get; set; }
  public DateTimeOffset? AcceptedAt { get; set; }
  public DateTimeOffset? CheckoutStartedAt { get; set; }
  public decimal PaidAmount { get; set; }
  public string? StatusReason { get; set; }
  public string? MoneyJson { get; set; }
  public string? IntentHash { get; set; }
}

public sealed class BookingLine
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid ReservationId { get; set; }
  public Guid SourceId { get; set; }
  public string Name { get; set; } = "";
  public int Quantity { get; set; }
  public decimal UnitPrice { get; set; }
  public string[] Inclusions { get; set; } = [];
  public Guid? OrderId { get; set; }
}

public sealed class BookingPaymentAttempt
{
  public Guid Id { get; set; }
  public string Currency { get; set; } = "";
  public string Recipient { get; set; } = "";
  public decimal ExpectedAmount { get; set; }
  public DateTimeOffset StartedAt { get; set; }
}

public sealed class BookingBenefit
{
  public Guid Id { get; set; }
  public string Code { get; set; } = Guid.NewGuid().ToString("N").ToUpperInvariant();
  public string Terms { get; set; } = "";
  public string Sponsor { get; set; } = "";
  public decimal Price { get; set; }
  public DateTimeOffset UseFrom { get; set; }
  public DateTimeOffset UseUntil { get; set; }
}

public sealed class Redemption
{
  public Guid Id { get; set; }
  public Guid StaffId { get; set; }
  public DateTimeOffset UsedAt { get; set; }
}

public sealed class ProviderReceipt
{
  public string Id { get; set; } = "";
  public Guid ReservationId { get; set; }
  public string TransactionId { get; set; } = "";
  public string Recipient { get; set; } = "";
  public decimal Amount { get; set; }
  public string Currency { get; set; } = "";
  public bool Paid { get; set; }
  public bool NeedsReconciliation { get; set; }
  public DateTimeOffset ReceivedAt { get; set; }
}

public sealed class DealEngagement
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid DealId { get; set; }
  public Guid EventId { get; set; }
  public string Viewer { get; set; } = "";
  public bool IsClick { get; set; }
  public DateTimeOffset OccurredAt { get; set; }
}
