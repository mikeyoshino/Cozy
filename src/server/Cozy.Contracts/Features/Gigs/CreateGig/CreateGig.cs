namespace Cozy.Features.Gigs.CreateGig;

public static class CreateGig
{
  public static class Route
  {
    public const string Pattern = "api/v1/venues/{venueId:guid}/gigs";
    public const string Name = "gigs.create";
  }

  public sealed record Command(
    Guid VenueId,
    DateOnly Date,
    TimeOnly StartsAt,
    TimeOnly EndsAt,
    string Title,
    IReadOnlyList<Guid> ArtistIds) : IRequest<Result<Response>>;

  public sealed record Response(Guid GigId);

  public sealed class Validator : AbstractValidator<Command>
  {
    public Validator()
    {
      RuleFor(command => command.VenueId).NotEmpty();
      RuleFor(command => command.Title).NotEmpty().MaximumLength(200);
      RuleFor(command => command.ArtistIds).NotEmpty();
      RuleFor(command => command.EndsAt).GreaterThan(command => command.StartsAt);
    }
  }
}
