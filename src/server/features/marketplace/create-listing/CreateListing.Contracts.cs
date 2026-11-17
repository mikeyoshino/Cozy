namespace Cozy.Features.Marketplace.CreateListing;

public static class CreateListing
{
  public static class Route
  {
    public const string Pattern = "api/v1/marketplace/listings";
    public const string Name = "listings.create";
  }

  public sealed record Command(Guid TicketId, decimal AskingPrice) : IRequest<Result<Response>>;

  public sealed record Response(Guid ListingId, decimal FaceValue, decimal AskingPrice);

  public sealed class Validator : AbstractValidator<Command>
  {
    public Validator()
    {
      RuleFor(command => command.TicketId).NotEmpty();
      RuleFor(command => command.AskingPrice).GreaterThan(0);
    }
  }
}
