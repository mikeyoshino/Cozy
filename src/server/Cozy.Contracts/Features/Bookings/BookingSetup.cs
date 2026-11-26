namespace Cozy.Contracts.Features.Bookings;

public sealed record BookingHours(TimeOnly OpensAt, TimeOnly ClosesAt);
public sealed record WeeklyBookingHours(DayOfWeek Day, BookingHours Hours);
public sealed record BookingSettings(int Version, WeeklyBookingHours[] WeeklyHours, int HorizonDays,
  int CutoffMinutesBeforeClose, int ArrivalStepMinutes, int HoldMinutes, int GraceMinutes,
  int PartyLimit, string PolicyText, int PolicyVersion, string? CoverImageUrl = null)
{
  public static BookingSettings Default => new(0, [], 30, 30, 30, 10, 15, 6, "", 0);
}

public sealed record BookingException(DateOnly Date, bool Closed, BookingHours? OverrideHours, string Reason, int Version);
public sealed record BookingNight(int Version, bool Published, Guid? PlanRevisionId, BookingProductKind[] EnabledProducts,
  BookingHours? EffectiveHours = null);

public sealed record NightTableDefault(Guid TableId, string Zone, int Capacity, BookingPriceBasis Basis, decimal BasisAmount,
  decimal Deposit, TimeOnly[]? AllowedArrivals = null, DateTimeOffset? SaleFrom = null, DateTimeOffset? SaleUntil = null);
public sealed record GenerateInventory(Guid RequestKey, Guid PlanRevisionId, DateOnly From, DateOnly To, DayOfWeek[] Weekdays,
  NightTableDefault[] TableDefaults, bool Preview);
public sealed record InventoryGenerationRow(DateOnly ServiceDate, Guid TableId, string Outcome, string? Reason);
public sealed record InventoryGenerationResult(int Created, int Skipped, int Conflicts, InventoryGenerationRow[] Rows);
public sealed record BookingTierInput(string Name, string Zone, decimal Price, int Capacity, int MaxPerBooking,
  DateTimeOffset SaleFrom, DateTimeOffset SaleUntil, int Version = 0);
public sealed record BookingTierItem(Guid Id, BookingTierInput Details, int Allocated);
