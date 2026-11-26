namespace Cozy.Contracts.Features.Gigs.GetVenueSchedule;

using Cozy.Contracts.Features.Promotions;

public sealed record GetVenueScheduleQuery(Guid VenueId, DateOnly? From, DateOnly? To)
  : IRequest<Result<GetVenueScheduleResponse>>
{
  public const string RouteTemplate = "api/v1/venues/{venueId:guid}/schedule";
  public const string RouteName = "venues-schedule";

  public string Path => $"api/v1/venues/{VenueId}/schedule";
}

public sealed record GetVenueScheduleResponse(Guid VenueId, string VenueName, IReadOnlyList<ScheduleGig> Gigs,
  IReadOnlyList<PublicOffer>? Offers = null);

public sealed record ScheduleGig(
  Guid Id,
  DateOnly Date,
  TimeOnly StartsAt,
  TimeOnly EndsAt,
  bool EndsNextDay,
  string Title,
  IReadOnlyList<ScheduleArtist> Artists,
  string Status = "Published",
  string? StageName = null,
  string? ImageUrl = null,
  string? CustomerMessage = null,
  IReadOnlyList<Guid>? GenreIds = null,
  bool StartsNextDay = false,
  bool IsMainStage = false);

public sealed record ScheduleArtist(Guid Id, string Name, string? ImageUrl = null);

public sealed class GetVenueScheduleValidator : AbstractValidator<GetVenueScheduleQuery>
{
  public GetVenueScheduleValidator()
  {
    RuleFor(request => request.VenueId).NotEmpty();
    RuleFor(request => request.To)
      .GreaterThanOrEqualTo(request => request.From!.Value)
      .When(request => request.From.HasValue && request.To.HasValue)
      .WithMessage("to must be on or after from");
  }
}
