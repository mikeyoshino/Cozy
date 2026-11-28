namespace Cozy.Application.Features.Parties.Queries;

using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.Queries;

public sealed class ListPartiesHandler(ICurrentUser caller, IPartyQueries parties) : IRequestHandler<ListPartiesQuery, Result<PartyPage>>
{
  public Task<Result<PartyPage>> Handle(ListPartiesQuery query, CancellationToken ct) =>
    caller.IsAuthenticated ? parties.ListAsync(new UserId(caller.UserId), query, ct)
      : Task.FromResult<Result<PartyPage>>(ApiError.From(CommonErrorCode.Unauthorized));
}
