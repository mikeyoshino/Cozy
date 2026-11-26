namespace Cozy.Contracts.Features.Promotions;

using System.Text.Json.Serialization;
using Cozy.Contracts.Features.Bookings;

public enum OfferKind { Amount, Percent, Benefit }
public enum DealState { Ready, Active, Paused, SoldOut, Ended }
public enum BookingState { Held, Confirmed, Expired, Failed, Reconciliation, Released }
public enum EngagementKind { Impression, Click }

/// <summary>One physical table during one sellable session. TableCode is stable across sessions.</summary>
public sealed record InventoryInput(string TableCode, string Zone, int Capacity, decimal Price,
  DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool OnSale, Guid? GigId = null, int Version = 0,
  DateOnly? ServiceDate = null, Guid? TableId = null, Guid? PlanRevisionId = null, BookingPriceBasis? Basis = null,
  decimal? Deposit = null, TimeOnly[]? AllowedArrivals = null, DateTimeOffset? SaleFrom = null, DateTimeOffset? SaleUntil = null);
public sealed record InventoryItem(Guid Id, InventoryInput Details, bool Available, bool Reserved = false);

public sealed record PromotionInput(string Name, string Description, OfferKind Kind, decimal Value, string Terms,
  string Sponsor, DateTimeOffset ClaimFrom, DateTimeOffset ClaimUntil, DateTimeOffset UseFrom, DateTimeOffset UseUntil,
  int? Quota, int PerAccount, string? Zone = null, string? TableCode = null, Guid? GigId = null,
  Guid? TicketTypeId = null, bool Stackable = false, int Version = 0, BookingPriceBasis? Basis = null,
  decimal? BasisAmount = null, decimal? Deposit = null, string[]? Inclusions = null, Guid[]? EligibleTableIds = null,
  int? MaxPartySize = null, TimeOnly? ArrivalBy = null);
public sealed record PromotionItem(Guid Id, PromotionInput Details);
public sealed record ActivateOffer(Guid PromotionId, int Version, int? Quota, DateTimeOffset EndsAt,
  Guid RequestKey, bool IsFlash = true);
public sealed record ChangeDeal(int Version, Guid RequestKey);
public sealed record DealItem(Guid Id, Guid PromotionId, string Name, DealState State, int? Remaining,
  int Available, DateTimeOffset EndsAt, int Version, bool IsFlash);
public sealed record DealReport(Guid DealId, string Name, int Viewers, int Clicks, int Confirmed, int Redeemed);
public sealed record BenefitCode(string Code, DateOnly? ServiceDate = null);
public sealed record SponsorOption(string Id, string Name);
public sealed record TicketOption(Guid Id, Guid GigId, string Name, decimal Price, int Available,
  string? GigTitle = null, DateTimeOffset? StartsAtUtc = null);

public sealed record OfferTable(Guid Id, string TableCode, string Zone, int Capacity, decimal OriginalPrice,
  decimal Price, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
public sealed record PublicOffer(Guid Id, Guid VenueId, string Name, string Description, OfferKind Kind, decimal Value,
  string Terms, string Sponsor, DateTimeOffset EndsAt, DateTimeOffset UseFrom, DateTimeOffset UseUntil,
  int? Remaining, int Available, bool IsFlash, IReadOnlyList<OfferTable> Tables, Guid? TicketTypeId = null,
  decimal? TicketOriginalPrice = null, decimal? TicketPrice = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BookingTicketLineInput(Guid TicketTypeId, int Quantity, string SelectionVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BookingCheckoutInput(string BookingName, int AcceptedPolicyVersion, bool AcceptedTerms, string PaymentMethod = "Hosted", string? PaymentEmail = null);
public sealed record BookingLineItem(Guid SourceId, string Name, int Quantity, decimal UnitPrice, IReadOnlyList<string> Inclusions);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HoldInput(Guid VenueId, Guid? DealId, Guid? InventoryId, Guid RequestKey, int Quantity = 1,
  Guid? TicketTypeId = null, DateOnly? ServiceDate = null, BookingProductKind? ProductKind = null, Guid? SessionId = null,
  int? PartySize = null, DateTimeOffset? ArrivalAt = null, string? SelectionVersion = null, Guid? GigId = null,
  IReadOnlyList<BookingTicketLineInput>? TicketLines = null);
public sealed record BookingItem(Guid Id, Guid VenueId, Guid? DealId, string Name, string? TableCode,
  BookingState State, decimal OriginalPrice, decimal Price, DateTimeOffset ExpiresAt, DateTimeOffset UseFrom,
  DateTimeOffset UseUntil, string Terms, string Sponsor, string? BenefitCode, DateTimeOffset? RedeemedAt,
  string PaymentReference, string? CheckoutUrl, IReadOnlyList<string>? TicketCodes = null,
  string? Reference = null, DateOnly? ServiceDate = null, string? TimeZoneId = null, string? VenueName = null,
  string? BookingName = null, int? PartySize = null, DateTimeOffset? ArrivalAt = null, Guid? GigId = null,
  DateTimeOffset? FirstPerformanceAt = null, BookingProductKind? ProductKind = null, IReadOnlyList<BookingLineItem>? Lines = null,
  BookingMoney? Money = null, decimal PaidAmount = 0, int? PolicyVersion = null, DateTimeOffset? AcceptedAt = null,
  string PaymentState = "Unpaid", string? StatusReason = null, string? ArrivalState = null, DateTimeOffset? ServerNow = null,
  string? EntitlementStatus = null, DateTimeOffset? CreatedAt = null, string? PaymentQrData = null, string? PaymentMethod = null, string? PaymentEmail = null);
public sealed record EngagementInput(EngagementKind Kind, Guid EventId, Guid? SessionId);
public sealed record BenefitInfo(string Code, string Name, string Terms, DateTimeOffset UseFrom, DateTimeOffset UseUntil,
  DateTimeOffset? RedeemedAt, Guid? RedeemedBy, bool AlreadyRedeemed = false);
