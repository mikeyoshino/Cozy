namespace Cozy.Application.Abstractions;

public interface IClubRoleRepository
{
  Task<Dictionary<Guid, string>> LockPermissionMasksAsync(Guid venueId, Guid previousRoleId, Guid assignedRoleId, CancellationToken ct);
}
