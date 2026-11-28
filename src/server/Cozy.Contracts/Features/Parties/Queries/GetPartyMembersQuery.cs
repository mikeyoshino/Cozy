namespace Cozy.Contracts.Features.Parties.Queries;

public sealed record GetPartyMembersQuery(Guid PartyId, bool Requests = false, string? Cursor = null, int Limit = 30) : IRequest<Result<PartyMemberPage>>
{
  public const string RouteTemplate = "api/v1/parties/{partyId:guid}/members";
  public const string RouteName = "parties.get-members";
  public const string RequestsRouteTemplate = "api/v1/parties/{partyId:guid}/requests";
  public const string RequestsRouteName = "parties.get-requests";
}

public sealed class GetPartyMembersValidator : AbstractValidator<GetPartyMembersQuery>
{
  public GetPartyMembersValidator()
  {
    RuleFor(x => x.PartyId).NotEmpty();
    RuleFor(x => x.Limit).InclusiveBetween(1, 100);
    RuleFor(x => x.Cursor).Must(x => x is null || (!string.IsNullOrWhiteSpace(x) && x.Length <= 1024));
  }
}
