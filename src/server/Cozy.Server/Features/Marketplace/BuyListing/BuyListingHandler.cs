namespace Cozy.Features.Marketplace.BuyListing;

using Cozy.Platform.Identity;

public sealed class BuyListingHandler(
  IListingStore listingStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<BuyListingRequest, Result<BuyListingResponse>>
{
  /// <remarks>
  /// This is the escrow entry point: the listing is reserved for 30 minutes so the buyer can pay
  /// into the platform account. Payment capture, proof upload and payout are the next slice.
  /// </remarks>
  public async Task<Result<BuyListingResponse>> Handle(
    BuyListingRequest command,
    CancellationToken cancellationToken)
  {
    var listing = await listingStore.GetAsync(new ListingId(command.ListingId), cancellationToken);

    if (listing is null)
    {
      return ApiError.From(MarketplaceErrorCode.ListingNotFound);
    }

    listing.Reserve(currentUser.UserId, DateTimeOffset.UtcNow);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new BuyListingResponse(listing.Id.Value, listing.Status.ToString(), listing.AskingPrice);
  }
}
