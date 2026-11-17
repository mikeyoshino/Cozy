namespace Cozy.Features.Gigs.GetVenueSchedule;

public static class GetVenueSchedule
{
  public static class Route
  {
    public const string Pattern = "api/v1/venues/{venueId:guid}/schedule";
    public const string Name = "venues.schedule";
  }

  public sealed record Query(Guid VenueId, DateOnly? From, DateOnly? To) : IRequest<Result<Response>>;

  public sealed record Response(Guid VenueId, string VenueName, IReadOnlyList<GigDto> Gigs);

  public sealed record GigDto(
    Guid Id,
    DateOnly Date,
    TimeOnly StartsAt,
    TimeOnly EndsAt,
    bool EndsNextDay,
    string Title,
    IReadOnlyList<ArtistDto> Artists);

  public sealed record ArtistDto(Guid Id, string Name);

  public sealed class Validator : AbstractValidator<Query>
  {
    public Validator()
    {
      RuleFor(query => query.VenueId).NotEmpty();
      RuleFor(query => query.To)
        .GreaterThanOrEqualTo(query => query.From!.Value)
        .When(query => query.From.HasValue && query.To.HasValue)
        .WithMessage("to must be on or after from");
    }
  }
}
