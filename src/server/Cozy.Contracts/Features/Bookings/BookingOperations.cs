namespace Cozy.Contracts.Features.Bookings;

using Cozy.Contracts.Features.Promotions;

public sealed record BookingRosterRow(Guid Id, string Reference, DateOnly ServiceDate, string? BookingName,
  string? TableCode, int? PartySize, DateTimeOffset ScheduledAt, BookingState State, decimal PaidAmount,
  decimal VenueBalance, DateTimeOffset? ArrivedAt);

public sealed record BookingRosterPage(BookingRosterRow[] Items, string? NextCursor);
public sealed record StaffBookingDetails(BookingRosterRow Booking, string Product, string Terms, BookingMoney? Money, StaffBookingLine[] Lines);
public sealed record StaffBookingLine(string Name, int Quantity, decimal UnitPrice);
public sealed record RecordBookingArrival(DateOnly ServiceDate, Guid RequestKey);
public sealed record ScanNightTicket(string Code, DateOnly ServiceDate, Guid RequestKey);
public sealed record BookingArrivalResult(DateTimeOffset ArrivedAt, bool AlreadyRecorded);

public sealed record PaymentCase(string Id, Guid BookingId, DateTimeOffset ReceivedAt, decimal Expected, decimal Received,
  string Currency, string Reason, int Version, string? Disposition, string? EvidenceRef, string? Note);
public sealed record PaymentCasePage(PaymentCase[] Items, string? NextCursor);
public sealed record ResolvePaymentCase(int Version, Guid RequestKey, string Disposition, string EvidenceRef, string Note);
