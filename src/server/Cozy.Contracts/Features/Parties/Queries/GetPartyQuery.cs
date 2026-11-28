namespace Cozy.Contracts.Features.Parties.Queries;

public sealed record GetPartyQuery(Guid PartyId) : IRequest<Result<PartyDto>>
{
  public const string RouteTemplate = "api/v1/parties/{partyId:guid}";
  public const string RouteName = "parties.get";
}

public sealed class GetPartyValidator : AbstractValidator<GetPartyQuery>
{
  public GetPartyValidator() => RuleFor(x => x.PartyId).NotEmpty();
}
