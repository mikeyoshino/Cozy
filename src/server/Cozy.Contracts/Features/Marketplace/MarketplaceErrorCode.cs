namespace Cozy.Contracts.Features.Marketplace;


public enum MarketplaceErrorCode
{
  [ApiError(404, "Listing not found.")] ListingNotFound = 1600,
  [ApiError(422, "The resale price cannot exceed the ticket's face value.")] PriceAboveFaceValue = 1601,
  [ApiError(409, "This listing is no longer available.")] ListingNotAvailable = 1602,
  [ApiError(422, "You cannot buy your own listing.")] SelfPurchase = 1603,
  [ApiError(409, "This ticket cannot be listed for sale.")] TicketNotListable = 1604,
  [ApiError(409, "The listing status is invalid.")] InvalidState = 1605
}
