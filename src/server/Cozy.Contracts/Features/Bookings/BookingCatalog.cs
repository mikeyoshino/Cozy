namespace Cozy.Contracts.Features.Bookings;

using System.Text.Json.Serialization;

[JsonConverter(typeof(JsonStringEnumConverter<BookingProductKind>))]
public enum BookingProductKind { Table, Deal, Tickets }

[JsonConverter(typeof(JsonStringEnumConverter<BookingPriceBasis>))]
public enum BookingPriceBasis { MinimumSpend, FixedPackage, Admission, LegacyFullPrice }

[JsonConverter(typeof(JsonStringEnumConverter<BookingDayState>))]
public enum BookingDayState { Open, Closed, Unpublished, Upcoming, SalesPaused, SoldOut, Cutoff }

public sealed record BookingMoney(string Currency, BookingPriceBasis Basis, decimal BasisAmount,
  decimal Deposit, decimal Fee, decimal PayNow, decimal VenueBalance);

public sealed record BookingStartingPrice(BookingProductKind Kind, decimal Amount, string Currency);
public sealed record BookingCalendarDay(DateOnly ServiceDate, BookingDayState State, DateTimeOffset? NextSaleAt,
  string? Reason, int ActCount, bool HasTables, bool HasTickets, bool HasDeals, BookingStartingPrice? StartingPrice);
public sealed record BookingCalendar(Guid VenueId, string TimeZoneId, DateOnly ServiceToday, DateOnly LastBookableDate,
  DateOnly? NextFrom, BookingCalendarDay[] Days);

public sealed record BookingFloorObject(Guid ObjectId, string Kind, string Label, int X, int Y, int Width, int Height, Guid? TableId);
public sealed record BookingTableOption(Guid TableId, Guid? SessionId, string Code, string Zone, int Capacity,
  bool Eligible, string? Reason, DateTimeOffset[] ArrivalInstants, BookingMoney? Money, string? SelectionVersion);
public sealed record BookingTicketTier(Guid TicketTypeId, string Name, string Zone, int CapacityRemaining,
  int MaxPerBooking, decimal UnitPrice, string SelectionVersion, bool Eligible, string? Reason);
public sealed record BookingEventOption(Guid GigId, string Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, BookingTicketTier[] Tiers);
public sealed record BookingDealSession(Guid SessionId, DateTimeOffset[] ArrivalInstants, BookingMoney Money, string SelectionVersion);
public sealed record BookingDealOption(Guid DealId, string Name, string Terms, DateTimeOffset SaleFrom, DateTimeOffset SaleUntil,
  DateTimeOffset UseFrom, DateTimeOffset UseUntil, int? Remaining, string[] Inclusions, int? MaxPartySize, BookingDealSession[] Sessions,
  string? Reason = null, DateTimeOffset? NextSaleAt = null);
public sealed record BookingOptions(Guid VenueId, DateOnly ServiceDate, string TimeZoneId, BookingDayState State,
  string? Reason, DateTimeOffset? NextSaleAt, Guid? PlanRevisionId, BookingFloorObject[] FloorObjects, BookingTableOption[] Tables,
  BookingEventOption[] Events, BookingDealOption[] Deals, int PolicyVersion, string PolicyText, int PartyLimit, int HoldMinutes);
