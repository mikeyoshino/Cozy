namespace Cozy.Application.Marketplace.BuyListing;

using Cozy.Application.Abstractions;

public sealed class BuyListingHandler(
  IListingRepository listingRepository,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<BuyListingCommand, Result<BuyListingResponse>>
{
  /// <remarks>
  /// This is the escrow entry point: the listing is reserved for 30 minutes so the buyer can pay
  /// into the platform account. Payment capture, proof upload and payout are the next slice.
  /// </remarks>
  public async Task<Result<BuyListingResponse>> Handle(
    BuyListingCommand command,
    CancellationToken cancellationToken)
  {
    var listing = await listingRepository.GetAsync(new ListingId(command.ListingId), cancellationToken);

    if (listing is null)
    {
      return ApiError.From(MarketplaceErrorCode.ListingNotFound);
    }

    listing.Reserve(currentUser.UserId, DateTimeOffset.UtcNow);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new BuyListingResponse(listing.Id.Value, listing.Status.ToString(), listing.AskingPrice);
  }
}
