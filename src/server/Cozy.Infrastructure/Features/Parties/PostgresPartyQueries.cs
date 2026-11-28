namespace Cozy.Infrastructure.Features.Parties;

using Cozy.Application.Features.Parties;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.Queries;
using Cozy.Domain.Features.Parties;
using Cozy.Infrastructure.Persistence;
using Npgsql;

public sealed class PostgresPartyQueries(CozyDbContext db, IPartyCursor cursor, TimeProvider clock) : IPartyQueries
{
  public async Task<Result<PartyDto>> GetAsync(UserId actor, Guid party, CancellationToken ct)
  {
    var row = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == party, ct);
    if (row is null) return ApiError.From(PartiesErrorCode.PartyNotFound);
    var room = await db.Conversations.AsNoTracking().Where(x => x.PartyId == party).Select(x => x.Id).SingleAsync(ct);
    var own = await db.PartyMembers.AsNoTracking().Where(x => x.PartyId == party && x.UserId == actor)
      .Select(x => (PartyMemberState?)x.State).SingleOrDefaultAsync(ct);
    return PostgresPartyCommands.Dto(row, room, own, clock.GetUtcNow());
  }

  public async Task<Result<PartyPage>> ListAsync(UserId actor, ListPartiesQuery query, CancellationToken ct)
  {
    var scope = $"party-list:{query.Section}";
    var after = query.Cursor is null ? null : cursor.Unprotect(query.Cursor, actor.Value, scope);
    if (query.Cursor is not null && after is null) return ApiError.From(CommonErrorCode.ValidationFailed);
    var now = clock.GetUtcNow();
    var tonightEnd = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById("Asia/Bangkok")).Date.AddDays(1).AddHours(6);
    var tonightUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(tonightEnd, DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById("Asia/Bangkok"));
    var ids = await db.Database.SqlQueryRaw<Guid>(
      """
      SELECT p.id AS "Value" FROM parties p
      WHERE (NOT @after OR p.id > @id)
        AND ((@section = 'mine' AND EXISTS (SELECT 1 FROM party_members m WHERE m.party_id = p.id AND m.user_id = @actor))
          OR (@section <> 'mine' AND p.state = 0 AND p.ends_at > @now
            AND (@section <> 'tonight' OR p.starts_at < @tonight)))
      ORDER BY p.id LIMIT @take
      """, new NpgsqlParameter("after", after is not null), new NpgsqlParameter("id", after ?? Guid.Empty),
      new NpgsqlParameter("section", query.Section), new NpgsqlParameter("actor", actor.Value), new NpgsqlParameter("now", now),
      new NpgsqlParameter("tonight", new DateTimeOffset(tonightUtc)), new NpgsqlParameter("take", query.Limit + 1)).ToArrayAsync(ct);
    var items = new List<PartyDto>();
    foreach (var id in ids.Take(query.Limit))
    {
      var item = await GetAsync(actor, id, ct);
      if (item.IsSuccess) items.Add(item.Value!);
    }
    return new PartyPage(items.ToArray(), ids.Length > query.Limit ? cursor.Protect(actor.Value, scope, ids[query.Limit - 1]) : null);
  }

  public async Task<Result<PartyMemberPage>> MembersAsync(UserId actor, GetPartyMembersQuery query, CancellationToken ct)
  {
    var party = await GetAsync(actor, query.PartyId, ct);
    if (!party.IsSuccess) return party.Error!;
    if (query.Requests ? party.Value!.HostId != actor.Value : party.Value!.OwnMembershipState != "Approved")
      return ApiError.From(CommonErrorCode.Forbidden);
    var scope = $"party-members:{query.PartyId:N}:{query.Requests}";
    var after = query.Cursor is null ? null : cursor.Unprotect(query.Cursor, actor.Value, scope);
    if (query.Cursor is not null && after is null) return ApiError.From(CommonErrorCode.ValidationFailed);
    var members = await db.Database.SqlQueryRaw<MemberProjection>(
      """
      SELECT m.user_id AS "UserId", u.display_name AS "DisplayName" FROM party_members m JOIN users u ON u.id = m.user_id
      WHERE m.party_id = @party AND m.state = @state AND (NOT @after OR m.user_id > @user)
      ORDER BY m.user_id LIMIT @take
      """, new NpgsqlParameter("party", query.PartyId), new NpgsqlParameter("state", query.Requests ? 0 : 1),
      new NpgsqlParameter("after", after is not null), new NpgsqlParameter("user", after ?? Guid.Empty),
      new NpgsqlParameter("take", query.Limit + 1)).ToArrayAsync(ct);
    return new PartyMemberPage(members.Take(query.Limit).Select(x => new PartyMemberDto(x.UserId, x.DisplayName, query.Requests ? "Pending" : "Approved")).ToArray(),
      members.Length > query.Limit ? cursor.Protect(actor.Value, scope, members[query.Limit - 1].UserId) : null);
  }
  private sealed class MemberProjection
  {
    public Guid UserId { get; set; }
    public string DisplayName { get; set; } = "";
  }
}
