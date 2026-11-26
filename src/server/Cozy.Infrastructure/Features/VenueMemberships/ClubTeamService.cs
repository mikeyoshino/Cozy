namespace Cozy.Infrastructure.Features.VenueMemberships;

using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Npgsql;

public sealed class ClubTeamService(IUnitOfWork unitOfWork, IClubRoleRepository clubRoles, ICurrentUser current) : IClubTeamService
{
  private readonly IRepository<ClubAuditEntry> clubAuditEntryRepository = unitOfWork.Repository<ClubAuditEntry>();
  private readonly IRepository<ClubMembership> clubMembershipRepository = unitOfWork.Repository<ClubMembership>();
  private readonly IRepository<ClubRoleRecord> clubRoleRecordRepository = unitOfWork.Repository<ClubRoleRecord>();
  private readonly IRepository<Venue> venueRepository = unitOfWork.Repository<Venue>();

  private IQueryable<ClubMembership> Members(Guid venueId) =>
    clubMembershipRepository.Query().Where(m => m.VenueId == venueId);

  public void StageAudit(Guid venueId, string action, Guid entityId, object? before, object? after) =>
    clubAuditEntryRepository.Add(ClubAuditEntry.Record(venueId, current.UserId, action, entityId, before, after));

  private Task<string?> ReadBits(Guid userId, Guid venueId, CancellationToken ct) =>
    Members(venueId).Where(m => m.UserId == userId && m.IsActive).Select(m => m.Role.Permission).SingleOrDefaultAsync(ct);

  public async Task<bool> HasPermissionAsync(Guid userId, Guid venueId, ClubPermission permission, CancellationToken ct)
  {
    var bits = await ReadBits(userId, venueId, ct);
    return bits is not null && ClubRolePermissions.HasPermission(bits, permission);
  }

  public async Task<bool> HasAnyPermissionAsync(Guid userId, Guid venueId, IReadOnlyList<ClubPermission> permissions, CancellationToken ct)
  {
    var bits = await ReadBits(userId, venueId, ct);
    return bits is not null && permissions.Any(permission => ClubRolePermissions.HasPermission(bits, permission));
  }

  public async Task<ClubVenueSummary[]> ListVenuesAsync(CancellationToken ct)
  {
    var roles = await clubMembershipRepository.Query().Where(m => m.UserId == current.UserId && m.IsActive)
      .Select(m => new { m.VenueId, RoleName = m.Role.Name })
      .ToDictionaryAsync(m => m.VenueId, m => m.RoleName, ct);
    var venueIds = roles.Keys.Select(id => new VenueId(id)).ToArray();
    var venues = await venueRepository.Query().AsNoTracking().Where(v => venueIds.Contains(v.Id)).OrderBy(v => v.Name)
      .Select(v => new { v.Id, v.Name, v.TimeZoneId, v.AddressLine, v.VenueType }).ToListAsync(ct);
    return venues.Select(v => new ClubVenueSummary(v.Id.Value, v.Name, v.TimeZoneId, roles[v.Id.Value], v.AddressLine, v.VenueType)).ToArray();
  }

  public async Task<Result<ClubPermission[]>> PermissionsAsync(Guid venueId, CancellationToken ct)
  {
    var bits = await ReadBits(current.UserId, venueId, ct);

    if (bits is null)
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    return Enum.GetValues<ClubPermission>().Where(p => ClubRolePermissions.HasPermission(bits, p)).ToArray();
  }

  public async Task<Result<ClubTeam>> ReadAsync(Guid venueId, CancellationToken ct)
  {
    if (!await CanManage(venueId, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var roles = await clubRoleRecordRepository.Query().Where(r => r.VenueId == venueId).OrderBy(r => r.Name)
      .Select(r => new ClubRoleInfo(r.Id, r.Name, r.Permission, r.Version,
        clubMembershipRepository.Query().Count(m => m.VenueId == venueId && m.RoleId == r.Id && m.IsActive))).ToArrayAsync(ct);
    var members = await Members(venueId).OrderBy(m => m.UserId)
      .Select(m => new ClubMemberInfo(m.UserId, m.RoleId, m.IsActive, m.Version)).ToArrayAsync(ct);
    return new ClubTeam(roles, members, await OwnerId(venueId, ct));
  }

  public async Task<Result<ClubRoleInfo>> CreateRoleAsync(Guid venueId, CreateClubRole input, CancellationToken ct)
  {
    if (!await CanManage(venueId, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var name = input.Name?.Trim();

    if (string.IsNullOrEmpty(name) || name.Length > 100)
    {
      return ApiError.From(CommonErrorCode.ValidationFailed);
    }

    var bits = "";
    if (input.CopyRoleId is Guid sourceId)
    {
      var source = await Role(venueId, sourceId, ct);

      if (source is null)
      {
        return ApiError.From(CommonErrorCode.NotFound);
      }

      bits = source.Permission;
    }
    var role = new ClubRoleRecord { VenueId = venueId, Name = name, Permission = bits };
    clubRoleRecordRepository.Add(role);
    var created = new ClubRoleInfo(role.Id, name, bits, role.Version, 0);
    return await Save(venueId, "role.created", role.Id, null, created, ct);
  }

  public async Task<Result<ClubRoleInfo>> UpdateRoleAsync(Guid venueId, Guid roleId, EditClubRole input, CancellationToken ct)
  {
    if (!await CanManage(venueId, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var role = await Role(venueId, roleId, ct);

    if (role is null)
    {
      return ApiError.From(CommonErrorCode.NotFound);
    }

    if (role.Version != input.Version)
    {
      return ApiError.From(CommonErrorCode.Conflict);
    }

    if (input.Changes is null || input.Changes.Keys.Any(p => !Enum.IsDefined(p)))
    {
      return ApiError.From(CommonErrorCode.ValidationFailed);
    }

    var memberCount = await Members(venueId).CountAsync(m => m.RoleId == role.Id && m.IsActive, ct);
    var before = new ClubRoleInfo(role.Id, role.Name, role.Permission, role.Version, memberCount);
    var bits = ClubRolePermissions.ApplyChanges(role.Permission, input.Changes);

    if (bits == role.Permission)
    {
      return before;
    }

    var owner = await OwnerId(venueId, ct);

    if (!ClubRolePermissions.HasPermission(bits, ClubPermission.StaffManage)
          && await Members(venueId).AnyAsync(m => m.UserId == owner && m.RoleId == roleId, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    role.Permission = bits;
    role.Version++;
    return await Save(venueId, "role.permissions", role.Id, before, before with { Permission = bits, Version = role.Version }, ct);
  }

  public Task<Result<ClubMemberInfo>> SetMemberAsync(Guid venueId, Guid userId, SetClubMember input, CancellationToken ct) =>
    unitOfWork.ExecuteInTransactionAsync(() => AssignMember(venueId, userId, input, ct), ct, result => result.IsSuccess);

  private async Task<Result<ClubMemberInfo>> AssignMember(Guid venueId, Guid userId, SetClubMember input, CancellationToken ct)
  {
    if (!await CanManage(venueId, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    if (userId == Guid.Empty)
    {
      return ApiError.From(CommonErrorCode.ValidationFailed);
    }

    if (userId == await OwnerId(venueId, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var member = await Members(venueId).SingleOrDefaultAsync(m => m.UserId == userId, ct);
    var previousRole = member?.RoleId ?? input.RoleId;
    // Hold both masks stable until the membership and its audit entry commit together.
    var roles = await clubRoles.LockPermissionMasksAsync(venueId, previousRole, input.RoleId, ct);

    if (!roles.TryGetValue(input.RoleId, out var assignedMask))
    {
      return ApiError.From(CommonErrorCode.NotFound);
    }

    if ((member?.Version ?? 0) != input.Version)
    {
      return ApiError.From(CommonErrorCode.Conflict);
    }

    ClubMemberInfo? before = null;
    if (member is null)
    {
      member = new ClubMembership { VenueId = venueId, UserId = userId };
      clubMembershipRepository.Add(member);
    }
    else
    {
      before = new ClubMemberInfo(userId, member.RoleId, member.IsActive, member.Version);

      if (member.RoleId == input.RoleId && member.IsActive == input.IsActive)
      {
        return before;
      }

      member.Version++;
    }
    member.IsActive = input.IsActive;
    member.RoleId = input.RoleId;
    var after = new ClubMemberInfo(userId, member.RoleId, member.IsActive, member.Version);
    return await Save(venueId, "member.assigned", userId,
      before is null ? null : MemberSnapshot(before, roles[before.RoleId]), after, ct, MemberSnapshot(after, assignedMask));
  }

  private static object MemberSnapshot(ClubMemberInfo member, string mask) =>
    new
    {
      member.UserId,
      member.RoleId,
      member.IsActive,
      member.Version,
      EffectivePermission = member.IsActive ? mask : new string('0', mask.Length)
    };

  public async Task<Result<ClubAuditInfo[]>> AuditAsync(Guid venueId, CancellationToken ct)
  {
    if (!await HasPermissionAsync(current.UserId, venueId, ClubPermission.AuditView, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    return await clubAuditEntryRepository.Query().Where(e => e.VenueId == venueId).OrderByDescending(e => e.At)
      .ThenByDescending(e => e.Id).Take(200)
      .Select(e => new ClubAuditInfo(e.Id, e.ActorId, e.Action, e.EntityId, e.At, e.Before, e.After)).ToArrayAsync(ct);
  }

  private Task<ClubRoleRecord?> Role(Guid venueId, Guid id, CancellationToken ct) =>
    clubRoleRecordRepository.Query().SingleOrDefaultAsync(r => r.VenueId == venueId && r.Id == id, ct);

  private Task<Guid> OwnerId(Guid venueId, CancellationToken ct) =>
    venueRepository.Query().Where(v => v.Id == new VenueId(venueId)).Select(v => v.OwnerUserId).SingleAsync(ct);

  private Task<bool> CanManage(Guid venueId, CancellationToken ct) =>
    HasPermissionAsync(current.UserId, venueId, ClubPermission.StaffManage, ct);

  private async Task<Result<T>> Save<T>(Guid venueId, string action, Guid id, object? before, T after,
    CancellationToken ct, object? auditAfter = null)
  {
    clubAuditEntryRepository.Add(ClubAuditEntry.Record(venueId, current.UserId, action, id, before, auditAfter ?? (object?)after));
    try
    {
      await unitOfWork.SaveChangesAsync(ct);
      return after;
    }
    catch (DbUpdateConcurrencyException)
    {
      return ApiError.From(CommonErrorCode.Conflict);
    }
    catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
    {
      return ApiError.From(CommonErrorCode.Conflict);
    }
  }
}
