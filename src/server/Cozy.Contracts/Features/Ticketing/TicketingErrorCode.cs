namespace Cozy.Contracts.Features.Ticketing;


public enum TicketingErrorCode
{
  [ApiError(404, "Ticket type not found.")] TicketTypeNotFound = 1500,
  [ApiError(409, "Not enough tickets are available.")] SoldOut = 1501,
  [ApiError(404, "Ticket not found.")] TicketNotFound = 1502,
  [ApiError(409, "This ticket has already been used or is unavailable.")] NotAdmissible = 1503,
  [ApiError(422, "Ticket sales are closed.")] SalesPaused = 1504,
  [ApiError(409, "The order status is invalid.")] InvalidState = 1505,
  [ApiError(409, "This request key was already used for another ticket order.")] RequestKeyConflict = 1506,
  [ApiError(503, "Ticket payment is unavailable at this venue.")] PaymentUnavailable = 1507,
  [ApiError(409, "This ticket hold has expired.")] HoldExpired = 1508,
  [ApiError(402, "The ticket payment failed.")] PaymentFailed = 1509,
  [ApiError(409, "The ticket payment requires review.")] PaymentReview = 1510
}
