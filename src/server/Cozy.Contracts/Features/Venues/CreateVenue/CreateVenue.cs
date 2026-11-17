namespace Cozy.Features.Venues.CreateVenue;

public static class CreateVenue
{
  public static class Route
  {
    public const string Pattern = "api/v1/venues";
    public const string Name = "venues.create";
  }

  public sealed record Command(
    string Name,
    string AddressLine,
    double Latitude,
    double Longitude,
    IReadOnlyList<Guid> GenreIds) : IRequest<Result<Response>>;

  public sealed record Response(Guid VenueId);

  public sealed class Validator : AbstractValidator<Command>
  {
    public Validator()
    {
      RuleFor(command => command.Name).NotEmpty().MaximumLength(160);
      RuleFor(command => command.AddressLine).NotEmpty().MaximumLength(400);
      RuleFor(command => command.Latitude).InclusiveBetween(-90, 90);
      RuleFor(command => command.Longitude).InclusiveBetween(-180, 180);
      RuleFor(command => command.GenreIds).NotEmpty();
    }
  }
}
