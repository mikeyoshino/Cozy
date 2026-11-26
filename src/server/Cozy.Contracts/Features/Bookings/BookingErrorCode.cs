namespace Cozy.Contracts.Features.Bookings;

public enum BookingErrorCode
{
  StockUnavailable = 8601,
  SelectionChanged = 8602,
  HoldExpired = 8603,
  CheckoutStarted = 8604,
  RequestKeyConflict = 8605
}
