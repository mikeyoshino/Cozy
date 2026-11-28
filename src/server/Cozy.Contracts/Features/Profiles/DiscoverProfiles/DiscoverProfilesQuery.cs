namespace Cozy.Contracts.Features.Profiles.DiscoverProfiles;

public sealed record DiscoverProfilesQuery(string? Cursor = null, int Limit = 30) : IRequest<Result<DiscoveryPage>>
{
  public const string RouteTemplate = "api/v1/profiles/discover";
  public const string RouteName = "profiles.discover";
  public string Path => $"{RouteTemplate}?limit={Limit}" +
    (Cursor is null ? "" : $"&cursor={Uri.EscapeDataString(Cursor)}");
}

public sealed class DiscoverProfilesValidator : AbstractValidator<DiscoverProfilesQuery>
{
  public DiscoverProfilesValidator()
  {
    RuleFor(query => query.Limit).InclusiveBetween(1, 100);
    RuleFor(query => query.Cursor)
      .Must(cursor => cursor is null || (!string.IsNullOrWhiteSpace(cursor) && cursor.Length <= 1024))
      .WithMessage("Cursor must be a non-empty protected discovery cursor of no more than 1024 characters.");
  }
}
