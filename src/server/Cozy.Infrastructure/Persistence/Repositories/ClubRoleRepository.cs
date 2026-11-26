namespace Cozy.Infrastructure.Persistence.Repositories;

using Cozy.Infrastructure.Features.VenueMemberships;

public sealed class ClubRoleRepository(CozyDbContext db) : IClubRoleRepository
{
  public Task<Dictionary<Guid, string>> LockPermissionMasksAsync(Guid venueId, Guid previousRoleId, Guid assignedRoleId, CancellationToken ct) =>
    db.Set<ClubRoleRecord>().FromSqlInterpolated($"""
      SELECT * FROM club_roles WHERE venue_id = {venueId}
        AND id IN ({previousRoleId}, {assignedRoleId}) FOR SHARE
      """).AsNoTracking().ToDictionaryAsync(role => role.Id, role => role.Permission, ct);
}
