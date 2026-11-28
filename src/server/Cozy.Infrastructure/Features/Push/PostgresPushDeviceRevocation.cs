namespace Cozy.Infrastructure.Features.Push;

using System.Security.Cryptography;
using System.Text;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Push;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Persistence;

public sealed class PostgresPushDeviceRevocation(CozyDbContext db, ISocialTransactionLocks locks)
{
  public Task<Result<OperationReceipt>> RemoveAsync(Guid actorId, Guid installationId, string secret, long revision, CancellationToken ct)
  {
    if (actorId == Guid.Empty || installationId == Guid.Empty || revision <= 0 || secret is not { Length: >= 32 and <= 128 })
      return Task.FromResult<Result<OperationReceipt>>(ApiError.From(CommonErrorCode.ValidationFailed));
    var proof = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    return db.ExecuteInTransactionAsync<Result<OperationReceipt>>(async () =>
    {
      await locks.LockAsync($"push-device:{installationId:N}", ct);
      var actor = new UserId(actorId);
      var device = await db.Set<SocialPushDevice>().SingleOrDefaultAsync(x => x.InstallationId == installationId, ct);
      if (device is not null && (device.SecretHash != proof || device.UserId != actor || revision < device.Revision ||
          (revision == device.Revision && device.PermissionGranted)))
        return ApiError.From(PushErrorCode.DeviceRevisionConflict);
      if (device is null)
      {
        device = new SocialPushDevice { InstallationId = installationId, UserId = actor, SecretHash = proof,
          TokenHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"revoked-installation:{installationId:N}"))) };
        db.Add(device);
      }
      var changed = device.Revision != revision || device.PermissionGranted;
      device.Revision = revision;
      device.PermissionGranted = false;
      await db.SaveChangesAsync(ct);
      return new OperationReceipt(changed);
    }, ct, result => result.IsSuccess);
  }
}
