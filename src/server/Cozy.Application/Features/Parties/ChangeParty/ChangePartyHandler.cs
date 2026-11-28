namespace Cozy.Application.Features.Parties.ChangeParty;

using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.ChangeParty;

public sealed class ChangePartyHandler(ICurrentUser caller, IPartyCommands parties) : IRequestHandler<ChangePartyCommand, Result<PartyDto>>
{
  public Task<Result<PartyDto>> Handle(ChangePartyCommand command, CancellationToken ct) =>
    caller.IsAuthenticated ? parties.ChangeAsync(new UserId(caller.UserId), command, ct)
      : Task.FromResult<Result<PartyDto>>(ApiError.From(CommonErrorCode.Unauthorized));
}
