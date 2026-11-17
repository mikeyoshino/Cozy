namespace Cozy.Contracts.Features.Marketplace.BuyListing;

public sealed record BuyListingCommand(Guid ListingId) : IRequest<Result<BuyListingResponse>>
{
  public const string RouteTemplate = "api/v1/marketplace/listings/{listingId:guid}/reserve";
  public const string RouteName = "listings-reserve";

  public string Path => $"api/v1/marketplace/listings/{ListingId}/reserve";
}

public sealed record BuyListingResponse(Guid ListingId, string Status, decimal Amount);

public sealed class BuyListingValidator : AbstractValidator<BuyListingCommand>
{
  public BuyListingValidator() => RuleFor(request => request.ListingId).NotEmpty();
}
