namespace Cozy.Application.Abstractions;

using Cozy.Contracts.Club;

public interface IClubAccess
{
  Task<bool> HasPermissionAsync(Guid userId, Guid venueId, ClubPermission permission, CancellationToken ct);

  Task<bool> HasAnyPermissionAsync(Guid userId, Guid venueId, IReadOnlyList<ClubPermission> permissions, CancellationToken ct);
}
