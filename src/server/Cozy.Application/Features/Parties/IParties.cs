namespace Cozy.Application.Features.Parties;

using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Contracts.Features.Parties.ChangeParty;
using Cozy.Contracts.Features.Parties.Queries;

public interface IPartyCommands
{
  Task<Result<PartyDto>> CreateAsync(UserId actor, CreatePartyCommand command, CancellationToken ct);
  Task<Result<PartyDto>> ChangeAsync(UserId actor, ChangePartyCommand command, CancellationToken ct);
}
public interface IPartyQueries
{
  Task<Result<PartyDto>> GetAsync(UserId actor, Guid party, CancellationToken ct);
  Task<Result<PartyPage>> ListAsync(UserId actor, ListPartiesQuery query, CancellationToken ct);
  Task<Result<PartyMemberPage>> MembersAsync(UserId actor, GetPartyMembersQuery query, CancellationToken ct);
}
public interface IPartyCursor
{
  string Protect(Guid actor, string scope, Guid after);
  Guid? Unprotect(string cursor, Guid actor, string scope);
}
