namespace Cozy.Features.Marketplace.BuyListing;

using Cozy.Platform.Identity;

public sealed class BuyListingHandler(
  IListingStore listingStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<BuyListing.Command, Result<BuyListing.Response>>
{
  /// <remarks>
  /// This is the escrow entry point: the listing is reserved for 30 minutes so the buyer can pay
  /// into the platform account. Payment capture, proof upload and payout are the next slice.
  /// </remarks>
  public async Task<Result<BuyListing.Response>> Handle(
    BuyListing.Command command,
    CancellationToken cancellationToken)
  {
    var listing = await listingStore.GetAsync(new ListingId(command.ListingId), cancellationToken);

    if (listing is null)
    {
      return ApiProblem.NotFound("listing_not_found", "ไม่พบประกาศขายนี้");
    }

    listing.Reserve(currentUser.UserId, DateTimeOffset.UtcNow);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new BuyListing.Response(listing.Id.Value, listing.Status.ToString(), listing.AskingPrice);
  }
}
