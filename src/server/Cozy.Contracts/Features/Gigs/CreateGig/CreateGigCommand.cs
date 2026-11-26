namespace Cozy.Contracts.Features.Gigs.CreateGig;

public sealed record CreateGigCommand(
  Guid VenueId,
  DateOnly Date,
  TimeOnly StartsAt,
  TimeOnly EndsAt,
  string Title,
  IReadOnlyList<Guid> ArtistIds) : IRequest<Result<CreateGigResponse>>
{
  public const string RouteTemplate = "api/v1/club/venues/{venueId:guid}/gigs";
  public const string RouteName = "gigs-create";

  public string Path => $"api/v1/club/venues/{VenueId}/gigs";
}

public sealed record CreateGigResponse(Guid GigId);

public sealed class CreateGigValidator : AbstractValidator<CreateGigCommand>
{
  public CreateGigValidator()
  {
    RuleFor(request => request.VenueId).NotEmpty();
    RuleFor(request => request.Title).NotEmpty().MaximumLength(200);
    RuleFor(request => request.ArtistIds).NotEmpty();
    RuleFor(request => request.EndsAt).NotEqual(request => request.StartsAt);
  }
}
