namespace Cozy.Contracts.Club;

public sealed record ClubVenueSummary(Guid Id, string Name, string TimeZoneId = "Asia/Bangkok",
  string? RoleName = null, string? AddressLine = null, string? VenueType = null);
public sealed record ClubRoleInfo(Guid Id, string Name, string Permission, int Version, int MemberCount);
public sealed record ClubMemberInfo(Guid UserId, Guid RoleId, bool IsActive, int Version);
public sealed record ClubTeam(ClubRoleInfo[] Roles, ClubMemberInfo[] Members, Guid OwnerId);
public sealed record CreateClubRole(string Name, Guid? CopyRoleId);
public sealed record EditClubRole(int Version, Dictionary<ClubPermission, bool> Changes);
public sealed record SetClubMember(Guid RoleId, bool IsActive, int Version);
public sealed record ClubAuditInfo(Guid Id, Guid ActorId, string Action, Guid EntityId,
  DateTimeOffset At, string? Before, string? After);
