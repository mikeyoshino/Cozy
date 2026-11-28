namespace Cozy.Application.Features.Parties.Queries;

using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.Queries;

public sealed class GetPartyMembersHandler(ICurrentUser caller, IPartyQueries parties) : IRequestHandler<GetPartyMembersQuery, Result<PartyMemberPage>>
{
  public Task<Result<PartyMemberPage>> Handle(GetPartyMembersQuery query, CancellationToken ct) =>
    caller.IsAuthenticated ? parties.MembersAsync(new UserId(caller.UserId), query, ct)
      : Task.FromResult<Result<PartyMemberPage>>(ApiError.From(CommonErrorCode.Unauthorized));
}
