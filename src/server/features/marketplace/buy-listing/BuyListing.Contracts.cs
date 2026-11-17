namespace Cozy.Features.Marketplace.BuyListing;

public static class BuyListing
{
  public static class Route
  {
    public const string Pattern = "api/v1/marketplace/listings/{listingId:guid}/reserve";
    public const string Name = "listings.reserve";
  }

  public sealed record Command(Guid ListingId) : IRequest<Result<Response>>;

  public sealed record Response(Guid ListingId, string Status, decimal Amount);

  public sealed class Validator : AbstractValidator<Command>
  {
    public Validator() => RuleFor(command => command.ListingId).NotEmpty();
  }
}
