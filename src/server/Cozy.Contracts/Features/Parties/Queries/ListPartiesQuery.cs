namespace Cozy.Contracts.Features.Parties.Queries;

public sealed record ListPartiesQuery(string Section = "upcoming", string? Cursor = null, int Limit = 30) : IRequest<Result<PartyPage>>
{
  public const string RouteTemplate = "api/v1/parties";
  public const string RouteName = "parties.list";
}

public sealed class ListPartiesValidator : AbstractValidator<ListPartiesQuery>
{
  public ListPartiesValidator()
  {
    RuleFor(x => x.Section).Must(x => x is "tonight" or "upcoming" or "mine");
    RuleFor(x => x.Limit).InclusiveBetween(1, 100);
    RuleFor(x => x.Cursor).Must(x => x is null || (!string.IsNullOrWhiteSpace(x) && x.Length <= 1024));
  }
}
