namespace Cozy.Application.Abstractions;

using Cozy.Contracts.Club;

public interface IClubTeamService : IClubAccess
{
  Task<ClubVenueSummary[]> ListVenuesAsync(CancellationToken ct);
  Task<Result<ClubPermission[]>> PermissionsAsync(Guid venueId, CancellationToken ct);
  Task<Result<ClubTeam>> ReadAsync(Guid venueId, CancellationToken ct);
  Task<Result<ClubRoleInfo>> CreateRoleAsync(Guid venueId, CreateClubRole input, CancellationToken ct);
  Task<Result<ClubRoleInfo>> UpdateRoleAsync(Guid venueId, Guid roleId, EditClubRole input, CancellationToken ct);
  Task<Result<ClubMemberInfo>> SetMemberAsync(Guid venueId, Guid userId, SetClubMember input, CancellationToken ct);
  Task<Result<ClubAuditInfo[]>> AuditAsync(Guid venueId, CancellationToken ct);
  void StageAudit(Guid venueId, string action, Guid entityId, object? before, object? after);
}
