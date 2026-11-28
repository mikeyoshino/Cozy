namespace Cozy.Application.Features.Parties.CreateParty;

using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.CreateParty;

public sealed class CreatePartyHandler(ICurrentUser caller, IPartyCommands parties) : IRequestHandler<CreatePartyCommand, Result<PartyDto>>
{
  public Task<Result<PartyDto>> Handle(CreatePartyCommand command, CancellationToken ct) =>
    caller.IsAuthenticated ? parties.CreateAsync(new UserId(caller.UserId), command, ct)
      : Task.FromResult<Result<PartyDto>>(ApiError.From(CommonErrorCode.Unauthorized));
}
