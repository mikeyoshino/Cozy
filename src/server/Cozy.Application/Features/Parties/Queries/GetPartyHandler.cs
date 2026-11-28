namespace Cozy.Application.Features.Parties.Queries;

using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.Queries;

public sealed class GetPartyHandler(ICurrentUser caller, IPartyQueries parties) : IRequestHandler<GetPartyQuery, Result<PartyDto>>
{
  public Task<Result<PartyDto>> Handle(GetPartyQuery query, CancellationToken ct) =>
    caller.IsAuthenticated ? parties.GetAsync(new UserId(caller.UserId), query.PartyId, ct)
      : Task.FromResult<Result<PartyDto>>(ApiError.From(CommonErrorCode.Unauthorized));
}
