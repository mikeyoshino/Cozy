namespace Cozy.Contracts.Features.Parties.ChangeParty;

public sealed record ChangePartyCommand(Guid PartyId, string Action, Guid? TargetUserId = null) : IRequest<Result<PartyDto>>
{
  public const string RouteTemplate = "api/v1/parties/{partyId:guid}/{operation}";
  public const string RouteName = "parties.change";
  public const string RequestRouteTemplate = "api/v1/parties/{partyId:guid}/requests";
  public const string RequestRouteName = "parties.request-membership";
  public const string DecisionRouteTemplate = "api/v1/parties/{partyId:guid}/requests/{userId:guid}/{operation}";
  public const string DecisionRouteName = "parties.decide-request";
}

public sealed class ChangePartyValidator : AbstractValidator<ChangePartyCommand>
{
  public ChangePartyValidator()
  {
    RuleFor(x => x.PartyId).NotEmpty();
    RuleFor(x => x.Action).Must(x => x is "request" or "approve" or "reject" or "withdraw" or "leave" or "end" or "cancel");
    RuleFor(x => x).Must(x => x.Action is "approve" or "reject"
      ? x.TargetUserId is { } target && target != Guid.Empty
      : x.TargetUserId is null);
  }
}
