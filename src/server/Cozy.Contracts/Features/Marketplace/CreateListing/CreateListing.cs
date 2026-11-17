namespace Cozy.Features.Marketplace.CreateListing;

public sealed record CreateListingRequest(Guid TicketId, decimal AskingPrice)
  : IRequest<Result<CreateListingResponse>>
{
  public const string RouteTemplate = "api/v1/marketplace/listings";
  public const string RouteName = "listings.create";

  public string Path => RouteTemplate;
}

public sealed record CreateListingResponse(Guid ListingId, decimal FaceValue, decimal AskingPrice);

public sealed class CreateListingValidator : AbstractValidator<CreateListingRequest>
{
  public CreateListingValidator()
  {
    RuleFor(request => request.TicketId).NotEmpty();
    RuleFor(request => request.AskingPrice).GreaterThan(0);
  }
}
